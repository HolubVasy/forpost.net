# The weekly health agent. Build with this folder as the context:
#   docker build -t forpost-health-agent agent/
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ForPost.HealthAgent/ForPost.HealthAgent.csproj ForPost.HealthAgent/
RUN dotnet restore ForPost.HealthAgent/ForPost.HealthAgent.csproj
COPY ForPost.HealthAgent/ ForPost.HealthAgent/
RUN dotnet publish ForPost.HealthAgent/ForPost.HealthAgent.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /out/ .
USER app
ENTRYPOINT ["dotnet", "ForPost.HealthAgent.dll"]
