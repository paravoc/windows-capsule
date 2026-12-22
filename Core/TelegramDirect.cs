using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace DynamicIsland.Core;

internal sealed record DirectTelegramChat(long Id, string Title, string Kind);
internal sealed record DirectTelegramNotice(string Chat, string Text, DateTimeOffset Created);

internal sealed class TelegramDirect
{
    internal enum Stage { Off, Starting, WaitingForQr, Qr, Password, Ready, Stopping, Error }

    sealed record Credentials(int ApiId, string ApiHash, byte[] DatabaseKey, bool WasAuthorized = false);

    static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland.Personal", "Telegram");
    static readonly string CredentialFile = Path.Combine(Root, "connection.dat");
    static readonly object LogLock = new();
    readonly Dictionary<long, DirectTelegramChat> chats = new();
    readonly object chatLock = new();
    readonly System.Windows.Threading.Dispatcher dispatcher;
    HashSet<long> selected = new();
    readonly HashSet<(long Chat, long Message)> delivered = new();
    readonly Queue<(long Chat, long Message)> deliveryOrder = new();
    volatile int client;
    volatile bool stopping;
    volatile bool loggingOut;
    bool qrRequested;
    Task? reader;
    Credentials? current;
    DateTimeOffset? freshAfter;
    internal Stage State { get; private set; }
    internal string Status { get; private set; } = "";
    internal string? QrLink { get; private set; }
    internal event Action<DirectTelegramNotice>? Received;
    internal event Action? LoggedOut;
    internal bool Saved => File.Exists(CredentialFile);

    internal TelegramDirect(System.Windows.Threading.Dispatcher dispatcher) => this.dispatcher = dispatcher;

    internal void UpdateSelection(IEnumerable<long> ids) => Volatile.Write(ref selected, ids.ToHashSet());

    internal DirectTelegramChat[] Chats()
    {
        lock (chatLock) return chats.Values.OrderBy(chat => chat.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal static bool ValidCredentials(string id, string hash) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int apiId) && apiId > 0 &&
        hash.Length == 32 && hash.All(Uri.IsHexDigit);

    internal bool Start(string? id = null, string? hash = null)
    {
        if (reader is { IsCompleted: false }) return false;
        try
        {
            Directory.CreateDirectory(Root);
            var saved = Saved ? LoadCredentials() : null;
            if (id != null && hash != null)
            {
                if (!ValidCredentials(id, hash)) return false;
                int apiId = int.Parse(id, CultureInfo.InvariantCulture);
                // Don't replace the app identity of an existing Telegram session.
                if (saved is { WasAuthorized: true } && (saved.ApiId != apiId || !string.Equals(saved.ApiHash, hash, StringComparison.OrdinalIgnoreCase)))
                {
                    SetStage(Stage.Error, "Для другого API ID сначала заверши текущую сессию Telegram.");
                    return false;
                }
                current = new Credentials(apiId, hash, saved?.DatabaseKey ?? RandomNumberGenerator.GetBytes(32), saved?.WasAuthorized == true);
                SaveCredentials(current);
            }
            else current = saved;
            if (current == null) return false;

            lock (chatLock) chats.Clear();
            delivered.Clear();
            deliveryOrder.Clear();
            stopping = loggingOut = qrRequested = false;
            freshAfter = null;
            SetStage(Stage.Starting, "Подключаюсь к Telegram…");
            reader = Task.Factory.StartNew(Receive, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            SetStage(Stage.Error, "Не удалось открыть сохранённые данные подключения Telegram.");
            return false;
        }
    }

    static Credentials LoadCredentials()
    {
        byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(CredentialFile), null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<Credentials>(raw) ?? throw new JsonException(); }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    static void SaveCredentials(Credentials credentials)
    {
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(credentials);
        try
        {
            var protectedData = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            var temp = CredentialFile + ".new";
            File.WriteAllBytes(temp, protectedData);
            File.Move(temp, CredentialFile, true);
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    void SetStage(Stage stage, string status, string? link = null)
    {
        State = stage;
        Status = status;
        QrLink = link;
    }

    void Post(Stage stage, string status, string? link = null) =>
        dispatcher.BeginInvoke(() => SetStage(stage, status, link));

    static string Request(string type, string? tag = null, params (string Name, object Value)[] fields)
    {
        var request = new Dictionary<string, object> { ["@type"] = type };
        if (tag != null) request["@extra"] = tag;
        foreach (var (name, value) in fields) request[name] = value;
        return JsonSerializer.Serialize(request);
    }

    void Send(string type, string? tag = null, params (string Name, object Value)[] fields)
    {
        var active = client;
        if (active > 0) Native.Send(active, Request(type, tag, fields));
    }

    internal void RetryQr()
    {
        if (State == Stage.WaitingForQr)
            Send("requestQrCodeAuthentication", "qr", ("other_user_ids", Array.Empty<string>()));
    }

    internal void EnterPassword(string password)
    {
        if (State != Stage.Password || password.Length == 0) return;
        SetStage(Stage.Starting, "Проверяю пароль Telegram…");
        Send("checkAuthenticationPassword", "password", ("password", password));
    }

    internal void MoreChats()
    {
        if (State != Stage.Ready) return;
        Send("loadChats", "main", ("chat_list", new Dictionary<string, string> { ["@type"] = "chatListMain" }), ("limit", 100));
        Send("loadChats", "archive", ("chat_list", new Dictionary<string, string> { ["@type"] = "chatListArchive" }), ("limit", 100));
    }

    internal void Stop(bool logout = false)
    {
        if (reader is not { IsCompleted: false } || stopping) return;
        stopping = true;
        loggingOut = logout;
        SetStage(Stage.Stopping, logout ? "Выхожу из сессии Telegram…" : "Закрываю подключение Telegram…");
        Send(logout ? "logOut" : "close", "stop");
    }

    internal void Shutdown()
    {
        Stop();
        try { reader?.Wait(TimeSpan.FromSeconds(4)); }
        catch (AggregateException) { }
    }

    static string String(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    static long Number(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)) return number;
        return long.TryParse(value.ValueKind == JsonValueKind.String ? value.GetString() : null, out number) ? number : 0;
    }

    static JsonElement Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value : default;

    void Receive()
    {
        try
        {
            lock (LogLock) Native.Execute(Request("setLogStream", null,
                ("log_stream", new Dictionary<string, string> { ["@type"] = "logStreamEmpty" })));
            client = Native.Create();
            Send("getOption", "version", ("name", "version"));
            if (stopping) Send(loggingOut ? "logOut" : "close", "stop");
            while (client > 0)
            {
                nint pointer = Native.Receive(.5);
                if (pointer == 0) continue;
                string? payload = Marshal.PtrToStringUTF8(pointer);
                if (payload == null) continue;
                using var document = JsonDocument.Parse(payload);
                var value = document.RootElement;
                if (Number(value, "@client_id") != client) continue;
                Process(value);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException or JsonException or UnauthorizedAccessException)
        {
            Post(Stage.Error, ex is IOException or UnauthorizedAccessException ? "TDLib не смогла открыть локальную папку." :
                "Не удалось запустить библиотеку Telegram. Проверь архитектуру и состав установки.");
        }
        finally
        {
            client = 0;
            if (current is { } credentials) CryptographicOperations.ZeroMemory(credentials.DatabaseKey);
            current = null;
        }
    }

    void Process(JsonElement root)
    {
        switch (String(root, "@type"))
        {
            case "error":
                Error(root);
                break;
            case "updateAuthorizationState":
                Authorize(Child(root, "authorization_state"));
                break;
            case "updateNewChat":
                CacheChat(Child(root, "chat"));
                break;
            case "updateChatTitle":
                long id = Number(root, "chat_id");
                lock (chatLock)
                    if (chats.TryGetValue(id, out var chat)) chats[id] = chat with { Title = String(root, "title") };
                break;
            case "updateNewMessage":
                if (!stopping) Publish(Child(root, "message"));
                break;
        }
    }

    void Error(JsonElement root)
    {
        long code = Number(root, "code");
        switch (String(root, "@extra"))
        {
            case "password":
                Post(Stage.Password, code == 400 ? "Пароль Telegram не принят. Проверь его и попробуй снова." : $"Telegram вернул ошибку {code}. Повтори ввод позже.");
                break;
            case "qr":
                Post(Stage.WaitingForQr, $"Telegram не выдал QR-код. Код ошибки {code}.");
                break;
            case "parameters":
                Send("close", "failed");
                Post(Stage.Error, $"Telegram не принял параметры подключения. Код ошибки {code}.");
                break;
            case "stop":
                stopping = loggingOut = false;
                Post(Stage.Ready, $"Telegram не завершил подключение. Код ошибки {code}.");
                break;
        }
    }

    void Authorize(JsonElement auth)
    {
        switch (String(auth, "@type"))
        {
            case "authorizationStateWaitTdlibParameters":
                if (stopping || current is not { } settings) break;
                Send("setTdlibParameters", "parameters",
                    ("database_directory", Path.Combine(Root, "Database")),
                    ("files_directory", Path.Combine(Root, "Files")),
                    ("database_encryption_key", Convert.ToBase64String(settings.DatabaseKey)),
                    ("use_file_database", false), ("use_chat_info_database", false),
                    ("use_message_database", false), ("use_secret_chats", false),
                    ("api_id", settings.ApiId), ("api_hash", settings.ApiHash),
                    ("system_language_code", "ru"), ("device_model", "Priliv for Windows"),
                    ("system_version", "Windows"), ("application_version", "1.9.0"));
                break;
            case "authorizationStateWaitPhoneNumber":
                if (!qrRequested && !stopping)
                {
                    qrRequested = true;
                    Send("requestQrCodeAuthentication", "qr", ("other_user_ids", Array.Empty<string>()));
                }
                break;
            case "authorizationStateWaitOtherDeviceConfirmation":
                var link = String(auth, "link");
                if (!stopping && link.StartsWith("tg://login?token=", StringComparison.Ordinal))
                    Post(Stage.Qr, "Telegram → Настройки → Устройства → Подключить устройство.", link);
                break;
            case "authorizationStateWaitPassword":
                if (!stopping) Post(Stage.Password, "Введи облачный пароль Telegram.");
                break;
            case "authorizationStateReady":
                if (stopping) break;
                freshAfter = DateTimeOffset.UtcNow;
                if (current is { WasAuthorized: false } credentials)
                {
                    current = credentials with { WasAuthorized = true };
                    try { SaveCredentials(current); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (CryptographicException) { }
                }
                Send("loadChats", "main", ("chat_list", new Dictionary<string, string> { ["@type"] = "chatListMain" }), ("limit", 100));
                Send("loadChats", "archive", ("chat_list", new Dictionary<string, string> { ["@type"] = "chatListArchive" }), ("limit", 100));
                Post(Stage.Ready, "Подключено");
                break;
            case "authorizationStateClosed":
                client = 0;
                dispatcher.BeginInvoke(() =>
                {
                    if (State != Stage.Error) SetStage(Stage.Off, "");
                    if (loggingOut)
                    {
                        try { File.Delete(CredentialFile); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        LoggedOut?.Invoke();
                    }
                });
                break;
            case "authorizationStateClosing":
            case "authorizationStateLoggingOut":
                break;
            default:
                if (!stopping) Post(Stage.WaitingForQr, "Для этого аккаунта Telegram запросил дополнительный шаг входа. Попробуй снова через QR.");
                break;
        }
    }

    void CacheChat(JsonElement chat)
    {
        var kind = String(Child(chat, "type"), "@type") switch
        {
            "chatTypePrivate" => "Личный чат",
            "chatTypeBasicGroup" => "Группа",
            "chatTypeSupergroup" => Child(Child(chat, "type"), "is_channel").ValueKind == JsonValueKind.True ? "Канал" : "Группа",
            _ => ""
        };
        var id = Number(chat, "id");
        var title = String(chat, "title");
        if (id == 0 || kind.Length == 0 || title.Length == 0) return;
        lock (chatLock) chats[id] = new DirectTelegramChat(id, title, kind);
    }

    void Publish(JsonElement message)
    {
        long chatId = Number(message, "chat_id");
        long timestamp = Number(message, "date");
        bool outgoing = Child(message, "is_outgoing").ValueKind == JsonValueKind.True;
        if (!ShouldNotify(Volatile.Read(ref selected), chatId, outgoing, timestamp, freshAfter)) return;
        var created = DateTimeOffset.FromUnixTimeSeconds(timestamp);
        long messageId = Number(message, "id");
        if (messageId == 0 || !delivered.Add((chatId, messageId))) return;
        deliveryOrder.Enqueue((chatId, messageId));
        if (deliveryOrder.Count > 2048) delivered.Remove(deliveryOrder.Dequeue());

        string title;
        lock (chatLock) title = chats.TryGetValue(chatId, out var chat) ? chat.Title : "Telegram";
        JsonElement content = Child(message, "content");
        string preview = String(Child(content, "text"), "text");
        if (preview.Length == 0) preview = String(Child(content, "caption"), "text");
        if (preview.Length == 0)
            preview = String(content, "@type") switch
            {
                "messagePhoto" => "Фото", "messageVideo" => "Видео",
                "messageVoiceNote" => "Голосовое сообщение", "messageDocument" => "Файл", "messageSticker" => "Стикер",
                _ => "Новое сообщение"
            };
        dispatcher.BeginInvoke(() =>
        {
            if (!stopping && Volatile.Read(ref selected).Contains(chatId))
                Received?.Invoke(new DirectTelegramNotice(title, preview, created));
        });
    }

    internal static bool ShouldNotify(IReadOnlySet<long> selection, long chat, bool outgoing, long timestamp, DateTimeOffset? enabledAt) =>
        enabledAt is { } time && !outgoing && timestamp > 0 && timestamp <= 253402300799L &&
        timestamp >= time.ToUnixTimeSeconds() && selection.Contains(chat);

    internal static bool VerifyNativeJson()
    {
        Native.Execute(Request("setLogStream", null,
            ("log_stream", new Dictionary<string, string> { ["@type"] = "logStreamEmpty" })));
        var id = Native.Create();
        Native.Send(id, Request("getOption", "probe", ("name", "version")));
        bool gotVersion = false, gotAuthorization = false, closeSent = false;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalSeconds < 8)
        {
            nint pointer = Native.Receive(.25);
            if (pointer == 0) continue;
            using var json = JsonDocument.Parse(Marshal.PtrToStringUTF8(pointer)!);
            var value = json.RootElement;
            if (Number(value, "@client_id") != id) continue;
            gotVersion |= String(value, "@extra") == "probe" &&
                String(value, "@type") == "optionValueString" && String(value, "value").Length != 0;
            string auth = String(Child(value, "authorization_state"), "@type");
            gotAuthorization |= auth == "authorizationStateWaitTdlibParameters";
            if (auth == "authorizationStateClosed") return gotVersion && gotAuthorization;
            if (gotVersion && gotAuthorization && !closeSent)
            {
                closeSent = true;
                Native.Send(id, Request("close"));
            }
        }
        if (!closeSent) Native.Send(id, Request("close"));
        return false;
    }

    static class Native
    {
        const string Library = "tdjson.dll";
        const DllImportSearchPath Search = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32;

        [DllImport(Library, EntryPoint = "td_create_client_id", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        internal static extern int Create();

        [DllImport(Library, EntryPoint = "td_send", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        internal static extern void Send(int id, [MarshalAs(UnmanagedType.LPUTF8Str)] string json);

        [DllImport(Library, EntryPoint = "td_receive", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        internal static extern nint Receive(double timeout);

        [DllImport(Library, EntryPoint = "td_execute", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        internal static extern nint Execute([MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    }
}
