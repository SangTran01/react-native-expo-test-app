FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /server
COPY nuget.config global.json ./
COPY src/CommuteGuardian.Api/CommuteGuardian.Api.csproj src/CommuteGuardian.Api/
RUN dotnet restore src/CommuteGuardian.Api
COPY src/ src/
RUN dotnet publish src/CommuteGuardian.Api --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# The host mounts persistent storage at /data. Without it, the database is lost on every deploy.
# This runs as root because hosts usually mount storage that only root can write to.
RUN mkdir /data
ENV ConnectionStrings__Database="Data Source=/data/commute-guardian.db"
EXPOSE 8080
ENTRYPOINT ["dotnet", "CommuteGuardian.Api.dll"]
