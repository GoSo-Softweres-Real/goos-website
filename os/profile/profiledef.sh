#!/usr/bin/env bash
# shellcheck disable=SC2034

iso_name="goos"
iso_label="GOOS_$(date +%Y%m)"
iso_publisher="GoSo Softwares <https://goso.softwares>"
iso_application="GoOS Gaming OS"
iso_version="$(date +%Y.%m.%d)"
install_dir="goos"
buildmodes=('iso')
bootmodes=('bios.syslinux.mbr' 'bios.syslinux.eltorito'
           'uefi-ia32.grub.esp' 'uefi-x64.grub.esp'
           'uefi-ia32.grub.eltorito' 'uefi-x64.grub.eltorito')
arch="x86_64"
pacman_conf="pacman.conf"
airootfs_image_type="squashfs"
airootfs_image_tool_options=('-comp' 'xz' '-Xbcj' 'x86' '-b' '1M' '-Xdict-size' '1M')
file_permissions=(
  ["/etc/shadow"]="0:0:400"
  ["/usr/local/bin/goos-session"]="0:0:755"
  ["/usr/local/bin/goos-firstboot"]="0:0:755"
)
