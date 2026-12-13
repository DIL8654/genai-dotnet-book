# Ship Desk (.NET). Build:  docker build -f deploy/Dockerfile --build-arg APP_VERSION=0.1.0 --build-arg APP_COMMIT=$(git rev-parse --short HEAD) -t ship-desk .
# Run from the ch19-ship-desk folder. NOT tried by the author: check the image tags against what the Microsoft registry offers today.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY final/ final/
COPY samples/ samples/
RUN dotnet publish final/AgentDesk/AgentDesk.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/runtime:10.0
RUN useradd --system --create-home --uid 10001 app
WORKDIR /app
COPY --from=build /out /app
COPY --from=build /src/samples /app/samples
COPY deploy/entrypoint.sh /app/entrypoint.sh
RUN chmod +x /app/entrypoint.sh && mkdir -p /app/runs && chown -R app /app
ARG APP_VERSION=dev
ARG APP_COMMIT=unknown
ENV APP_VERSION=$APP_VERSION APP_COMMIT=$APP_COMMIT SEARCH_SAMPLES=/app/samples AGENT_RUNS_DIR=/app/runs
USER app
ENTRYPOINT ["/app/entrypoint.sh"]
CMD ["version"]
