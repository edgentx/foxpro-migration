# Multi-stage so the runner host never needs a .NET SDK: the build happens in
# this image, and the deploy runner only needs docker. That is deliberate — the
# ARC runners are ephemeral and installing toolchains on cluster hosts is how
# build environments drift away from CI.
#
# Both base images are pinned by digest. To move them, resolve the digest of the
# current 10.0 tag and change the tag and the digest together.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
# NOT named VERSION. Docker exposes build args as environment variables to every
# RUN in the stage, and MSBuild reads environment variables as properties, so an
# arg called VERSION silently becomes the `Version` property for every project.
# A tag like `v8` is a perfectly good docker tag and not a valid assembly
# version, so `dotnet restore` fails before it has restored anything.
ARG BUILD_NUMBER=0
WORKDIR /src

# Restore against the project files alone first, so a source-only change reuses
# the cached package layer.
COPY Directory.Build.props FoxPro.sln ./
COPY src/FoxPro.Domain/FoxPro.Domain.csproj src/FoxPro.Domain/
COPY src/FoxPro.Ports/FoxPro.Ports.csproj src/FoxPro.Ports/
COPY src/FoxPro.Adapters.Sql/FoxPro.Adapters.Sql.csproj src/FoxPro.Adapters.Sql/
COPY src/FoxPro.Api/FoxPro.Api.csproj src/FoxPro.Api/
COPY tests/FoxPro.Domain.Tests/FoxPro.Domain.Tests.csproj tests/FoxPro.Domain.Tests/
COPY tests/FoxPro.Api.Tests/FoxPro.Api.Tests.csproj tests/FoxPro.Api.Tests/
COPY tests/FoxPro.SqlServer.Tests/FoxPro.SqlServer.Tests.csproj tests/FoxPro.SqlServer.Tests/
# The inventory CSV is an embedded resource of the adapters project, so restore
# needs it present before the project can even be evaluated.
COPY data/module-inventory.csv data/
RUN dotnet restore FoxPro.sln

COPY . .

# The equivalence test runs inside the image build. An image that cannot prove
# it agrees with the original FoxPro module has no business being pushed.
RUN dotnet test tests/FoxPro.Domain.Tests/FoxPro.Domain.Tests.csproj -c Release --nologo

RUN dotnet publish src/FoxPro.Api/FoxPro.Api.csproj -c Release -o /app/publish \
    /p:UseAppHost=false /p:Version=0.1.${BUILD_NUMBER}

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# The migrated extract of the Commonwealth's two attached DBF tables. In
# production this is replaced by a SQL Server connection string and the file
# goes away; see Database:Provider in the chart values.
COPY data/ma.db /app/ma.db

ENV DB_PATH=/app/ma.db \
    ASPNETCORE_URLS=http://0.0.0.0:8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true

# Non-root. The container reads one SQLite file and serves HTTP; it has no
# reason to hold any privilege beyond that.
RUN useradd --uid 10001 --no-create-home --shell /usr/sbin/nologin api \
    && chown -R 10001:10001 /app
USER 10001

EXPOSE 8080
ENTRYPOINT ["dotnet", "FoxPro.Api.dll"]
