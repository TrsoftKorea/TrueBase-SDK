#!/bin/zsh
# Google Play Developer API (service account) helper.
# Usage: play.sh next <package>                     -> highest uploaded versionCode + 1
#        play.sh upload <package> <file.aab> [track] -> upload and release to track (default internal)
#        play.sh check                               -> sign in with the key only
# Key: $PLAY_KEY (build.sh sets it for a game with its own key) or ~/private_keys/play-service-account.json
#      (Play Console user with release rights).
set -eo pipefail
KEY=${PLAY_KEY:-~/private_keys/play-service-account.json}
[[ -f "$KEY" ]] || { echo "== 플레이 서비스 계정 키 없음 — 맥에서 빌드 창의 업로드 키 등록에서 등록하세요" >&2; exit 2; }
CMD=$1; PKG=$2
[[ "$CMD" == check || -n "$PKG" ]] || { echo "사용법: play.sh next|upload <패키지> [aab] [트랙] | check" >&2; exit 2; }
API="https://androidpublisher.googleapis.com/androidpublisher/v3/applications/$PKG"
UP="https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/$PKG"
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
json() { python3 -I -c "import sys,json;d=json.load(open(sys.argv[1]));print(eval(sys.argv[2]))" "$@"; }

# OAuth token (JWT RS256 signed with the service account key).
json "$KEY" "d['private_key']" > "$TMP/k.pem"; chmod 600 "$TMP/k.pem"
EMAIL=$(json "$KEY" "d['client_email']")
b64() { openssl base64 -A | tr '+/' '-_' | tr -d '='; }
now=$(date +%s)
h=$(printf '{"alg":"RS256","typ":"JWT"}' | b64)
p=$(printf '{"iss":"%s","scope":"https://www.googleapis.com/auth/androidpublisher","aud":"https://oauth2.googleapis.com/token","iat":%d,"exp":%d}' "$EMAIL" $now $((now+3600)) | b64)
s=$(printf '%s.%s' "$h" "$p" | openssl dgst -sha256 -sign "$TMP/k.pem" | b64)
curl -sf -d grant_type=urn:ietf:params:oauth:grant-type:jwt-bearer -d assertion="$h.$p.$s" https://oauth2.googleapis.com/token > "$TMP/tok.json" \
  || { echo "== 플레이 인증 실패 — 서비스 계정 키가 맞는지, Google Cloud 에서 키를 지우지 않았는지 확인하세요" >&2; exit 1; }
TOK=$(json "$TMP/tok.json" "d['access_token']")
[[ "$CMD" == check ]] && { echo "== 플레이 키 로그인 확인 ($EMAIL)"; exit 0; }
call() { # method url [curl args...] -> body to stdout; prints API error and fails on HTTP >= 400
  local m=$1 u=$2; shift 2
  local code=$(curl -s -o "$TMP/out.json" -w '%{http_code}' -X "$m" -H "Authorization: Bearer $TOK" "$@" "$u")
  if (( code >= 400 )); then
    echo "플레이 API 오류 $code: $(cat "$TMP/out.json")" >&2
    (( code == 403 )) && echo "→ 서비스 계정에 출시 권한이 없습니다: Play Console › 사용자 및 권한에서 '출시 관리' 권한을 주세요(반영까지 수십 분 걸릴 수 있음)." >&2
    grep -qi "AD_ID\|advertising" "$TMP/out.json" && echo "→ 빌드의 AD_ID 권한과 Play Console 「광고 ID 신고」가 맞지 않습니다." >&2
    return 1
  fi
  cat "$TMP/out.json"
}
EDIT=$(call POST "$API/edits" -H 'Content-Type: application/json' -d '{}' | python3 -I -c "import sys,json;print(json.load(sys.stdin)['id'])")

case "$CMD" in
next)
  call GET "$API/edits/$EDIT/bundles" > "$TMP/bundles.json" || { call DELETE "$API/edits/$EDIT" >/dev/null 2>&1 || true; exit 1; }
  call GET "$API/edits/$EDIT/apks" > "$TMP/apks.json" || { call DELETE "$API/edits/$EDIT" >/dev/null 2>&1 || true; exit 1; }
  call DELETE "$API/edits/$EDIT" > /dev/null || true
  python3 -I -c "
import sys,json
v=[0]
for f,k in ((sys.argv[1],'bundles'),(sys.argv[2],'apks')):
    v+=[int(b['versionCode']) for b in json.load(open(f)).get(k,[])]
print(max(v)+1)" "$TMP/bundles.json" "$TMP/apks.json"
  ;;
upload)
  AAB=$3; TRACK=${4:-internal}
  [[ -f "$AAB" ]] || { echo "aab 없음: $AAB" >&2; exit 2; }
  echo "== 플레이 업로드 ($TRACK)"
  VC=$(call POST "$UP/edits/$EDIT/bundles?uploadType=media" -H 'Content-Type: application/octet-stream' --data-binary "@$AAB" \
       | python3 -I -c "import sys,json;print(json.load(sys.stdin)['versionCode'])")
  echo "== 올림: versionCode $VC"
  release() { call PUT "$API/edits/$EDIT/tracks/$TRACK" -H 'Content-Type: application/json' \
      -d "{\"track\":\"$TRACK\",\"releases\":[{\"versionCodes\":[\"$VC\"],\"status\":\"$1\"}]}" > /dev/null \
    && call POST "$API/edits/${EDIT}:commit" > /dev/null; }
  if release completed 2> "$TMP/err"; then
    echo "== $TRACK 트랙 출시 완료 (versionCode $VC)"
  elif grep -qi "draft" "$TMP/err"; then
    # Apps never published on Play accept only draft releases.
    release draft && echo "== $TRACK 트랙에 초안으로 올림 (versionCode $VC) — 아직 출시 전 앱이라 Play Console 에서 직접 출시해야 합니다"
  else
    cat "$TMP/err" >&2; exit 1
  fi
  ;;
*) echo "사용법: play.sh next|upload <패키지> [aab] [트랙]" >&2; exit 2;;
esac
