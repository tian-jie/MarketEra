FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["MarketEra.sln", "./"]
COPY ["src/", "src/"]
COPY ["tests/", "tests/"]
RUN dotnet restore "MarketEra.sln"

RUN dotnet publish "src/MarketEra.Api/MarketEra.Api.csproj" \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Trading__UseFileSnapshots=true

COPY --from=build /app/publish ./
RUN --mount=type=bind,target=/context \
    if [ ! -s /context/web-build/index.html ]; then \
      echo 'Missing web-build/index.html in the Docker context. From the repository root, run sh scripts/build-docker.sh with your Cocos project path, or supply the complete Cocos Web export.' >&2; \
      exit 1; \
    fi && mkdir -p wwwroot && cp -R /context/web-build/. wwwroot/ \
    && sed 's|<head>|<head><meta name="marketera-api" content="same-origin">|' /context/web-build/index.html > wwwroot/index.html \
    && grep -Fq '<meta name="marketera-api" content="same-origin">' wwwroot/index.html
RUN mkdir -p /app/App_Data && chmod 0777 /app/App_Data

EXPOSE 8080

ENTRYPOINT ["dotnet", "MarketEra.Api.dll"]
