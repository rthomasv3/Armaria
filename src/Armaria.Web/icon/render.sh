#!/usr/bin/env bash
# Builds every app icon file in ../public from icon.svg. Run it
# after changing the icon, then commit what it writes. Needs Inkscape (PNGs) and
# ImageMagick (favicon.ico); the normal build needs neither.
#
#   public/icon.svg                the rounded tile, as the SVG favicon
#   public/favicon.ico             16, 32 and 48 px, for browsers and tools that ask for it
#   public/apple-touch-icon.png    180 px, full square (iOS rounds it itself)
#   public/icon-192.png            manifest icon ("any"), the rounded tile
#   public/icon-512.png            manifest icon ("any"), the rounded tile
#   public/icon-maskable-512.png   manifest icon ("maskable"): full square, the art scaled
#                                  to 85% so it stays inside the middle 80% Android keeps
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
public="$here/../public"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

color='#4f46e5'
art="$(sed -n '/<!-- art: start -->/,/<!-- art: end -->/p' "$here/icon.svg" | sed '1d;$d')"
if [ -z "$art" ]; then
  echo "No art between the markers in icon.svg." >&2
  exit 1
fi

# svg <file> <background> <art wrapper start> <art wrapper end>
svg() {
  {
    echo '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512">'
    echo "  $2"
    echo "  $3"
    echo "$art"
    echo "  $4"
    echo '</svg>'
  } > "$1"
}

svg "$work/tile.svg" "<rect width=\"512\" height=\"512\" rx=\"112\" fill=\"$color\" />" '<g>' '</g>'
svg "$work/full.svg" "<rect width=\"512\" height=\"512\" fill=\"$color\" />" '<g>' '</g>'
svg "$work/maskable.svg" "<rect width=\"512\" height=\"512\" fill=\"$color\" />" \
  '<g transform="translate(256 256) scale(0.85) translate(-256 -256)">' '</g>'

# png <svg> <size> <out>
png() {
  inkscape "$1" --export-type=png --export-width="$2" --export-height="$2" --export-filename="$3" 2> /dev/null
}

cp "$work/tile.svg" "$public/icon.svg"
png "$work/full.svg" 180 "$public/apple-touch-icon.png"
png "$work/tile.svg" 192 "$public/icon-192.png"
png "$work/tile.svg" 512 "$public/icon-512.png"
png "$work/maskable.svg" 512 "$public/icon-maskable-512.png"
for size in 16 32 48; do
  png "$work/tile.svg" "$size" "$work/favicon-$size.png"
done
magick "$work/favicon-16.png" "$work/favicon-32.png" "$work/favicon-48.png" "$public/favicon.ico"

echo "Wrote the icons to $(cd "$public" && pwd)."
