#!/bin/zsh
# Usage: asc_builds.sh list|next <bundle_id>   (key: see asc_token.sh)
BUNDLE=$2
[[ -n "$BUNDLE" ]] || { echo "사용법: asc_builds.sh list|next <번들 ID>" >&2; exit 2; }
tok=$(zsh "${0:A:h}/asc_token.sh") || exit 2
api="https://api.appstoreconnect.apple.com/v1"
app=$(curl -sf -H "Authorization: Bearer $tok" "$api/apps?filter%5BbundleId%5D=$BUNDLE" | python3 -I -c "import sys,json;d=json.load(sys.stdin)['data'];print(d[0]['id']) if d else sys.exit(1)") || { echo "App Store Connect 에 앱 없음 또는 조회 실패: $BUNDLE" >&2; exit 1; }
if [[ "$1" == next ]]; then
  curl -sf -H "Authorization: Bearer $tok" "$api/builds?filter%5Bapp%5D=$app&limit=200&fields%5Bbuilds%5D=version" \
   | python3 -I -c "import sys,json
v=[int(b['attributes']['version']) for b in json.load(sys.stdin)['data'] if b['attributes']['version'].isdigit()]
print(max(v,default=0)+1)"
else
  curl -sf -H "Authorization: Bearer $tok" "$api/builds?filter%5Bapp%5D=$app&sort=-uploadedDate&limit=5" \
   | python3 -I -c "import sys,json
for b in json.load(sys.stdin)['data']:
    a=b['attributes'];print(a['version'],a['processingState'],a['uploadedDate'])"
fi
