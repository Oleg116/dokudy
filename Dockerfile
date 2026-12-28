FROM node:24-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY api/ api/
COPY data/ data/
RUN dotnet publish api/Dokudy.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /src/web/dist/web/browser wwwroot/
# The app folder is read-only for this user, so events go to /tmp and do not survive a restart.
ENV ASPNETCORE_HTTP_PORTS=10000 Events__DatabasePath=/tmp/dokudy/events.db
EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["dotnet", "Dokudy.Api.dll"]
