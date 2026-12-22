# Builds and exports a Windows desktop app. The final stage only contains files.
ARG SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e
FROM $SDK_IMAGE AS checks
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY global.json ./
COPY tests/PortableChecks/ tests/PortableChecks/
COPY Core/AppSettings.cs Core/Notes.cs Core/TelegramInbox.cs Core/UpdateManifest.cs Core/UpdateFeed.cs Core/
COPY Core/SteamDownloads.cs Core/UTorrentDownloads.cs Core/GamePing.cs Core/Weather.cs Core/VpnStatus.cs Core/
COPY UI/NoteStorageChecks.cs UI/
RUN dotnet run --project tests/PortableChecks/PortableChecks.csproj -c Release

FROM checks AS build
COPY DynamicIsland.csproj packages.lock.json ./
RUN dotnet restore DynamicIsland.csproj --locked-mode
COPY . .
ARG RID=win-x64
RUN case "$RID" in win-x64|win-arm64) ;; *) echo "Use win-x64 or win-arm64" >&2; exit 1 ;; esac \
    && dotnet publish DynamicIsland.csproj --no-restore -c Release -r "$RID" --self-contained false -o /export \
    && test -s /export/DynamicIsland.exe && test -s /export/LICENSE \
    && test -s /export/THIRD-PARTY-NOTICES.txt && test -s /export/PresentMon-LICENSE.txt

FROM scratch AS export
COPY --from=build /export/ /
