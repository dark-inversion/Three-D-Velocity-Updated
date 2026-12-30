#!/usr/bin/env bash
# Builds OpenAL Soft, the game's sound library, for iPhones and Apple's simulator, on a Mac with Xcode:
# ios/native/<sdk>/libopenal.a, which becomes part of the app itself.
#
#   ios/build-openal.sh [iphonesimulator] [iphoneos]
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
# The same version as android/build-openal.sh.
openal_version=1.24.3 openal_commit=dc7d7054a5b4f3bec1dc23a42fd616a0847af948
work="${WORK_DIR:-$(mktemp -d)}"
[ $# -gt 0 ] || set -- iphonesimulator iphoneos

git clone -q --depth 1 -b "$openal_version" https://github.com/kcat/openal-soft "$work/openal-soft"
[ "$(git -C "$work/openal-soft" rev-parse HEAD)" = "$openal_commit" ] || { echo "The OpenAL Soft tag has moved."; exit 1; }

for sdk in "$@"; do
	arch=arm64
	[ "$sdk" = iphoneos ] || arch="$(uname -m)" # the simulator runs programs of the Mac's own kind
	cmake -S "$work/openal-soft" -B "$work/build-$sdk" -DCMAKE_BUILD_TYPE=Release -DLIBTYPE=STATIC \
		-DCMAKE_SYSTEM_NAME=iOS -DCMAKE_OSX_SYSROOT="$sdk" -DCMAKE_OSX_ARCHITECTURES="$arch" -DCMAKE_OSX_DEPLOYMENT_TARGET=17.0 \
		-DALSOFT_REQUIRE_COREAUDIO=ON -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_TESTS=OFF -DALSOFT_INSTALL=OFF
	cmake --build "$work/build-$sdk" --parallel "$(sysctl -n hw.ncpu)" --target OpenAL
	mkdir -p "$here/native/$sdk"
	# With the small libraries it is made of, if they were built apart.
	libtool -static -o "$here/native/$sdk/libopenal.a" $(find "$work/build-$sdk" -name '*.a')
done
ls -l "$here"/native/*
