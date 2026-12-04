#!/usr/bin/env bash
# Builds libshokado_shim.so and std.sbc into Renderer/Native/bin/linux-x64.
# Usage: build.sh <shokado source directory>   (or set SHOKADO_SRC)
set -euo pipefail

SRC=${1:-${SHOKADO_SRC:-}}
if [ -z "$SRC" ]; then
	echo "usage: build.sh <shokado source directory>" >&2
	exit 2
fi

HERE=$(cd "$(dirname "$0")" && pwd)
OUT=$HERE/../bin/linux-x64
OBJ=$HERE/obj/linux
CC=${CC:-cc}
FLAGS="-std=c11 -O2 -DNDEBUG -fPIC -fvisibility=hidden -w -I$SRC/src/lib/shokado -I$SRC/src/lib/bento -I$SRC/src/bin -I$HERE"

mkdir -p "$OUT" "$OBJ/lib" "$OBJ/shim" "$OBJ/tool"

for file in "$SRC"/src/lib/shokado/*.c "$SRC"/src/lib/bento/*.c; do
	$CC $FLAGS -c "$file" -o "$OBJ/lib/$(basename "$file" .c).o"
done

$CC $FLAGS -c "$HERE/shokado_shim.c" -o "$OBJ/shim/shokado_shim.o"
$CC -shared -o "$OUT/libshokado_shim.so" "$OBJ"/lib/*.o "$OBJ"/shim/*.o -lpthread -ldl -lm

# std.sbc comes from the shokado compiler
for file in bto_c bto_host skd_host; do
	$CC $FLAGS -c "$SRC/src/bin/$file.c" -o "$OBJ/tool/$file.o"
done
$CC -o "$OBJ/bto_c" "$OBJ"/lib/*.o "$OBJ"/tool/*.o -lpthread -ldl -lm
"$OBJ/bto_c" -o "$OUT/std.sbc" "$SRC/std/std.bento"

echo "built $OUT"
