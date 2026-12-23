#!/bin/sh
# Looks for the few things Three-D Velocity needs from your Linux system, and offers to install what is missing.
# Everything else the game needs is inside the download.
#
#   ./check-requirements.sh            checks, says what it found, and offers to install what is missing
#   ./check-requirements.sh --startup  the same, but silent when all is well and doesn't ask twice about the same
#                                      thing. The AppImage runs this each time it starts.
#
# It never stops the game from starting: whatever happens here, the AppImage starts the game afterwards.

startup=
[ "${1:-}" = "--startup" ] && startup=1

libs="$( (ldconfig -p || /sbin/ldconfig -p || /usr/sbin/ldconfig -p) 2> /dev/null)"

# True if any of the named libraries is installed, or if this system has no list to look in (NixOS, for example):
# better to say nothing than to ask for something that is there.
have_lib() {
	[ -n "$libs" ] || return 0
	for lib in "$@"; do
		case "$libs" in *"$lib "*) return 0 ;; esac
	done
	return 1
}

missing=
packages=
# need KEY DESCRIPTION APT DNF PACMAN ZYPPER: notes a missing thing and the packages that provide it.
need() {
	missing="$missing $1"
	echo "Three-D Velocity: missing $2." >&2
	case "$manager" in
		apt-get) packages="$packages $3" ;;
		dnf) packages="$packages $4" ;;
		pacman) packages="$packages $5" ;;
		zypper) packages="$packages $6" ;;
	esac
}

manager=
for m in apt-get dnf pacman zypper; do
	if command -v "$m" > /dev/null 2>&1; then
		manager="$m"
		break
	fi
done

# The oldest C library the game's sound and window code runs on. It is part of the system, so it can't be installed.
glibc="$(getconf GNU_LIBC_VERSION 2> /dev/null | sed -n 's/^glibc 2\.\([0-9]*\).*/\1/p')"
if [ -n "$glibc" ] && [ "$glibc" -lt 34 ]; then
	echo "Three-D Velocity: this Linux version is too old for the game (it has glibc 2.$glibc, and the game needs 2.34)." >&2
	echo "It needs Ubuntu 22.04, Debian 12, Fedora 35, or anything newer." >&2
fi

have_lib libstdc++.so.6 && have_lib libgcc_s.so.1 ||
	need cpp "the C++ library, which the game can't start without" "libstdc++6 libgcc-s1" "libstdc++ libgcc" gcc-libs "libstdc++6 libgcc_s1"
have_lib libssl.so.3 libssl.so.4 libssl.so.1.1 ||
	need openssl "OpenSSL, which online play and updates use" openssl openssl openssl openssl
have_lib libspeechd.so.2 || command -v spd-say > /dev/null 2>&1 ||
	need speech "Speech Dispatcher, which speaks the game's menus" speech-dispatcher speech-dispatcher "speech-dispatcher espeak-ng" speech-dispatcher
have_lib libpulse.so.0 libasound.so.2 ||
	need sound "a sound library (PulseAudio's or ALSA's)" libpulse0 pulseaudio-libs libpulse libpulse0

skipped="${XDG_DATA_HOME:-$HOME/.local/share}/three-d-velocity/requirements-skipped"

if [ -z "$missing" ]; then
	rm -f "$skipped" 2> /dev/null
	[ -n "$startup" ] || echo "Three-D Velocity: everything the game needs from your system is installed."
	exit 0
fi

packages="${packages# }"
case "$manager" in
	apt-get) install="apt-get update; apt-get install -y $packages" ;;
	dnf) install="dnf install -y $packages" ;;
	pacman) install="pacman -S --needed --noconfirm $packages" ;;
	zypper) install="zypper --non-interactive install $packages" ;;
	*)
		echo "Install it with your system's package manager, then start the game again." >&2
		exit 1
		;;
esac
echo "To install what is missing: sudo sh -c '$install'" >&2

# Already answered "no" to this same list.
if [ -n "$startup" ] && [ "$(cat "$skipped" 2> /dev/null)" = "$missing" ]; then
	exit 1
fi

if [ "$(id -u)" = 0 ]; then
	as_root=
elif [ -t 0 ] && command -v sudo > /dev/null 2>&1; then
	as_root=sudo
elif command -v pkexec > /dev/null 2>&1; then
	as_root=pkexec
else
	exit 1
fi

# Ask in the terminal, or in a window when the game was started from the desktop.
question="Three-D Velocity needs something your system doesn't have. Install it now? Packages: $packages"
if [ -t 0 ] && [ -t 2 ]; then
	printf '%s [y/n] ' "$question" >&2
	read -r answer
	case "$answer" in [Yy]*) yes=1 ;; *) yes= ;; esac
elif [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] && command -v zenity > /dev/null 2>&1; then
	zenity --question --title="Three-D Velocity" --text="$question" 2> /dev/null && yes=1 || yes=
elif [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] && command -v kdialog > /dev/null 2>&1; then
	kdialog --title "Three-D Velocity" --yesno "$question" 2> /dev/null && yes=1 || yes=
else
	exit 1
fi

if [ -z "$yes" ]; then
	mkdir -p "$(dirname "$skipped")" && echo "$missing" > "$skipped"
	echo "Not installing. The game won't ask about this again." >&2
	exit 1
fi

# From the root folder, because root can't look inside a running AppImage.
cd /
if $as_root sh -c "$install" >&2; then
	echo "Three-D Velocity: installed." >&2
else
	echo "Three-D Velocity: that didn't work. Try the command above yourself." >&2
	exit 1
fi
