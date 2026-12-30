# Build from the repository root (the build needs shared/GlobalAssemblyInfo.cs):
#         docker build -t tdvserver -f TDV/TDVServer/Dockerfile .
# Run:    docker run -d --name tdvserver -p 4444:4444 -p 4445:4445 -v tdvdata:/data tdvserver
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/GlobalAssemblyInfo.cs shared/
COPY TDV/PacketConnection.cs TDV/TrackFile.cs TDV/JetTypes.cs TDV/FlightModel.cs TDV/StrikeMissionFile.cs TDV/PilotSkill.cs TDV/SectorMath.cs TDV/StrikeEditorPresets.cs TDV/ChopperTactics.cs TDV/
COPY TDV/missions/ TDV/missions/
COPY TDV/Tracks/ TDV/Tracks/
COPY TDV/TDVServer/ TDV/TDVServer/
RUN dotnet publish TDV/TDVServer/TDVServer.csproj -c Release -o /app \
    -p:UseAppHost=true

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENV TDV_DATA_DIR=/data \
    TDV_LOG_TO_FILE=false \
    TDV_INTERACTIVE=false \
    TDV_LOG=info,error,chat
RUN mkdir -p /data && chown $APP_UID /data
VOLUME /data
EXPOSE 4444 4445 4567 6969 60385 32000
USER $APP_UID
ENTRYPOINT ["./TDVServer"]
