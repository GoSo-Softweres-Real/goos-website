FROM ubuntu:24.04

ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    bash ca-certificates curl file git python3 coreutils \
    && rm -rf /var/lib/apt/lists/*

# Build context: GoTon source is mounted at /work
WORKDIR /work

LABEL org.opencontainers.image.title="GoTon Builder" \
      org.opencontainers.image.vendor="GoSo Softwares" \
      org.opencontainers.image.version="1.0.5"
