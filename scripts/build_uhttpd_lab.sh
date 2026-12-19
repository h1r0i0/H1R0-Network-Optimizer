#!/bin/sh
# Host-only build from already downloaded sources. No fetch, router or system install.
set -eu
prefix=$PWD/out
export PKG_CONFIG_PATH=$prefix/lib/pkgconfig LD_LIBRARY_PATH=$prefix/lib C_INCLUDE_PATH=$prefix/include LIBRARY_PATH=$prefix/lib
compile() {
 project=$1
 revision=$2
 shift 2
 test "$(git -C "$project" rev-parse HEAD)" = "$revision"
 git -C "$project" diff --quiet HEAD
 cmake -B "build-$project" -S "$project" -DCMAKE_PREFIX_PATH="$prefix" -DCMAKE_INSTALL_PREFIX="$prefix" "$@"
 cmake --build "build-$project" -j 3
 cmake --install "build-$project"
}
compile json-c 41a55cfcedb54d9c1874f2f0eb07b504091d7e37 -DBUILD_TESTING=OFF
compile libubox 859f7dc923ed3bc9c4f33f8acbd4487fcf1d0bf7 -DBUILD_LUA=OFF -DBUILD_EXAMPLES=OFF
compile ustream-ssl 56be6cb483d6dc241a46a01b477e45af062123dd
compile uhttpd 93b05e0b65d91c23c5aa8fdde378df1f174ec71d -DUBUS_SUPPORT=OFF -DUCODE_SUPPORT=OFF -DLUA_SUPPORT=OFF
