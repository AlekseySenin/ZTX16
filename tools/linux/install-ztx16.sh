#!/usr/bin/env bash
# Installs or updates ZTX16 on 64-bit Linux (x86_64), from the latest build on GitHub.
#
#   bash install-ztx16.sh            install, or update to the newest build
#   bash install-ztx16.sh --remove   remove ZTX16 (your projects stay)
#
# It puts the program in ~/.local/share/ztx16-app and adds "ZTX16" and "Оновити ZTX16" to the app menu and
# the desktop. Nothing needs sudo.

set -u

REPO="AlekseySenin/ZTX16"
# The release to install from. publish.ps1 puts the branch's release here (main and editors: latest-build; another
# branch X: X-build), so an installed build keeps updating from its own branch. ZTX16_TAG overrides it.
TAG="${ZTX16_TAG:-latest-build}"
BASE="${ZTX16_BASE:-https://github.com/$REPO/releases/download/$TAG}"   # ZTX16_BASE: another place, for testing
APP_DIR="$HOME/.local/share/ztx16-app"
MENU_DIR="$HOME/.local/share/applications"
BIN_DIR="$HOME/.local/bin"                 # the "ztx16" command
LOG_FILE="$HOME/ztx16-log.txt"             # what ZTX16 printed the last time it started

say() { printf '%s\n' "$*"; }

# Keeps a terminal window open at the end, so the messages can be read.
finish() {
    say ""
    if [ -t 1 ] && [ -r /dev/tty ]; then
        say "Натисніть Enter, щоб закрити це вікно."
        read -r _ < /dev/tty || true
    fi
    exit "$1"
}

fail() {
    say ""
    say "ПОМИЛКА: $*"
    finish 1
}

# The update replaces the folder this script may run from, so it runs from a copy.
if [ "${ZTX16_INSTALLER_COPY:-}" != "1" ] && [ -f "$0" ]; then
    copy=$(mktemp) || fail "не вдалося створити тимчасовий файл."
    cp "$0" "$copy"
    ZTX16_INSTALLER_COPY=1 exec bash "$copy" "$@"
fi

desktop_dir() {
    local dir=""
    if command -v xdg-user-dir > /dev/null 2>&1; then
        dir=$(xdg-user-dir DESKTOP 2> /dev/null)
    fi
    if [ -z "$dir" ] || [ ! -d "$dir" ]; then
        dir="$HOME/Desktop"
    fi
    printf '%s' "$dir"
}

if [ "${1:-}" = "--remove" ]; then
    desk=$(desktop_dir)
    rm -rf "$APP_DIR"
    rm -f "$MENU_DIR/ztx16.desktop" "$MENU_DIR/ztx16-update.desktop" "$desk/ztx16.desktop" "$desk/ztx16-update.desktop"
    rm -f "$BIN_DIR/ztx16" "$LOG_FILE"
    say "ZTX16 видалено. Ваші проєкти залишилися на місці."
    finish 0
fi

if [ "${ZTX16_RERUN:-}" != "1" ]; then
    say "=== Встановлення ZTX16 ==="
    say ""
fi

# 1. ZTX16 runs only on 64-bit Linux: .NET has no 32-bit Linux version.
arch=$(uname -m)
# A 64-bit kernel can run a 32-bit system (Debian "i386"): uname then says x86_64, but the 64-bit libraries
# ZTX16 needs are missing. dpkg tells the system's own architecture.
if [ "$arch" = "x86_64" ] && command -v dpkg > /dev/null 2>&1; then
    system=$(dpkg --print-architecture 2> /dev/null)
    if [ -n "$system" ] && [ "$system" != "amd64" ]; then
        fail "ядро цього Linux 64-бітне, але сама система 32-бітна ($system).
ZTX16 потребує 64-бітної системи: у цій йому бракує 64-бітних бібліотек.
Поставте 64-бітний Linux, наприклад Debian 12 з LXDE (процесор це підтримує)."
    fi
fi

if [ "$arch" != "x86_64" ]; then
    fail "ZTX16 працює лише на 64-бітному Linux (x86_64), а ця система — $arch.
Якщо процесор 64-бітний (команда «grep -o -w lm /proc/cpuinfo» виводить «lm»),
поставте 64-бітний Linux, наприклад Debian 12 з LXDE."
fi

# Steps 2-5 download the newest build. After an update the new installer runs again (ZTX16_RERUN=1) only to
# set up the menu and the command its own way, so it skips them.
if [ "${ZTX16_RERUN:-}" != "1" ]; then

# 2. A download tool: curl or wget.
if command -v curl > /dev/null 2>&1; then
    get() { curl -fL --progress-bar -o "$2" "$1"; }
    get_quiet() { curl -fsSL -o "$2" "$1"; }
elif command -v wget > /dev/null 2>&1; then
    get() { wget -q --show-progress -O "$2" "$1"; }
    get_quiet() { wget -q -O "$2" "$1"; }
else
    fail "немає програми для завантаження. Встановіть її командою: sudo apt install curl"
fi

tmp=$(mktemp -d) || fail "не вдалося створити тимчасову папку."
trap 'rm -rf "$tmp"' EXIT

# 3. Which build is the newest, and is it already here?
say "Перевіряю останню версію на GitHub..."
get_quiet "$BASE/version.txt" "$tmp/version.txt" || fail "не вдалося зв'язатися з GitHub. Перевірте інтернет."
new=$(head -n 1 "$tmp/version.txt")
old=""
if [ -f "$APP_DIR/version.txt" ]; then
    old=$(head -n 1 "$APP_DIR/version.txt")
fi

if [ -n "$old" ] && [ "$new" = "$old" ] && [ -f "$APP_DIR/ZTX16" ]; then
    say "У вас уже найновіша версія: $new"
    chmod +x "$APP_DIR/ZTX16"
else
    # 4. Download and unpack it.
    say "Завантажую ZTX16 ($new)..."
    get "$BASE/ZTX16-linux-x64.tar.gz" "$tmp/ztx16.tar.gz" || fail "не вдалося завантажити ZTX16. Перевірте інтернет."
    tar -xzf "$tmp/ztx16.tar.gz" -C "$tmp" || fail "архів пошкоджений. Спробуйте ще раз."
    [ -f "$tmp/ZTX16-linux-x64/ZTX16" ] || fail "в архіві немає програми ZTX16."

    # 5. Put it in place of the old one.
    mkdir -p "$(dirname "$APP_DIR")"
    rm -rf "$APP_DIR"
    mv "$tmp/ZTX16-linux-x64" "$APP_DIR" || fail "не вдалося скопіювати ZTX16 у $APP_DIR."
    chmod +x "$APP_DIR/ZTX16"
    [ -f "$APP_DIR/install-ztx16.sh" ] && chmod +x "$APP_DIR/install-ztx16.sh"
    printf '%s\n' "$new" > "$APP_DIR/version.txt"
    if [ -n "$old" ]; then
        say "Оновлено: $old → $new"
    else
        say "Встановлено: $new"
    fi

    # The rest (menu, command) is done by the installer that came with the new build.
    if [ -f "$APP_DIR/install-ztx16.sh" ]; then
        ZTX16_RERUN=1 ZTX16_INSTALLER_COPY= exec bash "$APP_DIR/install-ztx16.sh"
    fi
fi

fi   # ZTX16_RERUN

# The "ztx16" command: starts ZTX16 and writes everything it prints to ~/ztx16-log.txt (from the menu too),
# so an error can be read by opening that file.
mkdir -p "$BIN_DIR"
cat > "$BIN_DIR/ztx16" << EOF
#!/bin/sh
cd "$APP_DIR" || exit 1
echo "ZTX16 \$(cat "$APP_DIR/version.txt"), started \$(date)" > "$LOG_FILE"
"$APP_DIR/ZTX16" "\$@" 2>&1 | tee -a "$LOG_FILE"
EOF
chmod +x "$BIN_DIR/ztx16"

# 6. The app menu and the desktop: ZTX16 and its updater.
mkdir -p "$MENU_DIR"
cat > "$MENU_DIR/ztx16.desktop" << EOF
[Desktop Entry]
Type=Application
Name=ZTX16
Comment=Фантастичний комп'ютер ZTX16
Exec="$BIN_DIR/ztx16"
Path=$APP_DIR
Icon=$APP_DIR/ztx16.png
Terminal=false
Categories=Development;Game;
EOF

cat > "$MENU_DIR/ztx16-update.desktop" << EOF
[Desktop Entry]
Type=Application
Name=Оновити ZTX16
Comment=Завантажити останню версію ZTX16 з GitHub
Exec=bash "$APP_DIR/install-ztx16.sh"
Icon=$APP_DIR/ztx16.png
Terminal=true
Categories=Development;Game;
EOF

chmod +x "$MENU_DIR/ztx16.desktop" "$MENU_DIR/ztx16-update.desktop"
if command -v update-desktop-database > /dev/null 2>&1; then
    update-desktop-database "$MENU_DIR" > /dev/null 2>&1 || true
fi

desk=$(desktop_dir)
if [ -d "$desk" ]; then
    for name in ztx16.desktop ztx16-update.desktop; do
        cp "$MENU_DIR/$name" "$desk/$name"
        chmod +x "$desk/$name"
        # Some desktops ask before they start a shortcut they did not make; this marks it as trusted.
        if command -v gio > /dev/null 2>&1; then
            gio set "$desk/$name" metadata::trusted true > /dev/null 2>&1 || true
        fi
    done
fi

say ""
say "Готово! ZTX16 є в меню програм і на робочому столі."
say "Щоб оновити ZTX16 пізніше, запустіть «Оновити ZTX16»."
say ""
say "У терміналі ZTX16 запускає команда:  ztx16"
say "(якщо вона ще «not found», вийдіть із системи й увійдіть знову)."
say "Усе, що програма пише при запуску, зберігається у файлі ztx16-log.txt"
say "у вашій домашній папці: його можна відкрити подвійним кліком."
finish 0
