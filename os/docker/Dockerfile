FROM archlinux:latest

RUN pacman -Syu --noconfirm && \
    pacman -S --noconfirm archiso grub dosfstools mtools squashfs-tools erofs-utils \
      xorriso git bash && \
    pacman -Scc --noconfirm

WORKDIR /work

LABEL org.opencontainers.image.title="GoOS Builder" \
      org.opencontainers.image.vendor="GoSo Softwares"
