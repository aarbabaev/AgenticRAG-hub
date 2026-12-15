FROM node:24-bookworm-slim AS web
WORKDIR /src/Web
COPY Web/package*.json ./
RUN npm ci
COPY Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/ Shared/
COPY Specialist/ Specialist/
COPY Hub/ Hub/

FROM build AS publish-agent
RUN dotnet publish Specialist -c Release -o /out

FROM build AS publish-hub
COPY --from=web /src/Hub/wwwroot/ Hub/wwwroot/
RUN dotnet publish Hub -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV Urls=http://+:8080
EXPOSE 8080
RUN mkdir /data && chown app:app /data
USER $APP_UID

FROM runtime AS specialist
COPY --from=publish-agent --chown=app:app /out/ ./
ENV ConnectionStrings__People="Data Source=/tmp/people.db" DocumentStore=/tmp/documents
ENTRYPOINT ["dotnet","Specialist.dll"]

FROM runtime AS hub
COPY --from=publish-hub --chown=app:app /out/ ./
ENTRYPOINT ["dotnet","Hub.dll"]
