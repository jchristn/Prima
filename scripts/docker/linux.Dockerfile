# The Linux packaging tools for scripts/docker/build-linux.sh: the .NET 10 SDK, fpm (for .deb and .rpm), rpm and
# appimagetool. The repository and the NuGet cache are mounted at run time, not copied in.
FROM mcr.microsoft.com/dotnet/sdk:10.0

ENV DEBIAN_FRONTEND=noninteractive \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    APPIMAGE_EXTRACT_AND_RUN=1

RUN apt-get update \
    && apt-get install -y --no-install-recommends ruby ruby-dev build-essential rpm file squashfs-tools desktop-file-utils \
    && gem install --no-document fpm \
    && rm -rf /var/lib/apt/lists/*

# appimagetool is itself an AppImage; APPIMAGE_EXTRACT_AND_RUN lets it run without FUSE, which containers lack.
RUN arch="$(uname -m)" \
    && curl -fsSL -o /usr/local/bin/appimagetool \
        "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-${arch}.AppImage" \
    && chmod +x /usr/local/bin/appimagetool
