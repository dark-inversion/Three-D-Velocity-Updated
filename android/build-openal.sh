#!/usr/bin/env bash
# Builds OpenAL Soft, the game's sound library, for Android: android/native/<abi>/libopenal.so.
# (The package the computer versions use has no Android library.) Sound goes out through Google's Oboe, for a short delay.
#
#   ANDROID_NDK_HOME=/path/to/ndk android/build-openal.sh [abi...]
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
openal_version=1.24.3 openal_commit=dc7d7054a5b4f3bec1dc23a42fd616a0847af948
oboe_version=1.9.3
work="${WORK_DIR:-$(mktemp -d)}"
[ $# -gt 0 ] || set -- arm64-v8a x86_64

git clone -q --depth 1 -b "$openal_version" https://github.com/kcat/openal-soft "$work/openal-soft"
git clone -q --depth 1 -b "$oboe_version" https://github.com/google/oboe "$work/oboe"
[ "$(git -C "$work/openal-soft" rev-parse HEAD)" = "$openal_commit" ] || { echo "The OpenAL Soft tag has moved."; exit 1; }

# (cstdlib: a header OpenAL Soft bundles forgets it, which newer NDKs no longer hide.)
for abi in "$@"; do
	cmake -S "$work/openal-soft" -B "$work/build-$abi" -DCMAKE_BUILD_TYPE=Release \
		-DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
		-DANDROID_ABI="$abi" -DANDROID_PLATFORM=android-28 -DANDROID_STL=c++_static -DCMAKE_CXX_FLAGS="-include cstdlib" -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON \
		-DOBOE_SOURCE="$work/oboe" -DALSOFT_REQUIRE_OBOE=ON \
		-DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_TESTS=OFF -DALSOFT_INSTALL=OFF
	cmake --build "$work/build-$abi" --parallel "$(nproc)" --target OpenAL
	mkdir -p "$here/native/$abi"
	cp -L "$work/build-$abi/libopenal.so" "$here/native/$abi/"
	"$ANDROID_NDK_HOME"/toolchains/llvm/prebuilt/*/bin/llvm-strip --strip-unneeded "$here/native/$abi/libopenal.so"
done
ls -l "$here"/native/*
