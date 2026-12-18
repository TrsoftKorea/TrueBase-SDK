#!/bin/zsh
# Upload keys and signing for builds on this Mac. The 맥에서 빌드 window (업로드 키 등록) sends the files
# and calls this; nothing here needs a person at the Mac.
# Usage: keys.sh status <game>                 -> what a build of <game> would use, one "name<TAB>value" line each
#        keys.sh check-asc <asc.env>           -> sign in to App Store Connect with that key
#        keys.sh import-cert <file.p12> <password-file>  -> add a signing certificate to the build keychain
# Per game: ~/.truebase/keys/<game>/{asc.env, AuthKey_<id>.p8, play.json}, ~/.truebase/signing/<game>.json.
# Missing -> this Mac's defaults (~/private_keys/asc.env, ~/private_keys/play-service-account.json).
set -eo pipefail
BIN="${0:A:h}"; CMD=$1
KC=~/Library/Keychains/build.keychain-db; KCPW=~/private_keys/build-keychain.pw

identities() { security find-identity -v -p codesigning "$KC" 2>/dev/null | sed -n 's/^ *[0-9]*) [0-9A-F]* "\(.*\)"$/\1/p'; }

case "$CMD" in
status)
  GAME=$2; [[ "$GAME" =~ '^[A-Za-z0-9_-][A-Za-z0-9._-]*$' ]] || { echo "게임 이름이 이상함: $GAME" >&2; exit 2; }
  K=~/.truebase/keys/$GAME
  SIGNING=$(SIGNING="$HOME/.truebase/signing/$GAME.json"; C=~/Project/BuildOut/games/$GAME/build.conf
            [[ -f "$C" ]] && source "$C" >/dev/null 2>&1; print -r -- "${~SIGNING}")
  row() { printf '%s\t%s\n' "$1" "$2"; }
  [[ -f "$SIGNING" ]] && row "Android 서명" "이 게임" || row "Android 서명" "없음"

  if [[ -f "$K/asc.env" ]]; then E="$K/asc.env"; W="이 게임"; elif [[ -f ~/private_keys/asc.env ]]; then E=~/private_keys/asc.env; W="맥 기본"; else E=""; fi
  if [[ -n "$E" ]]; then
    ( source "$E"; row "App Store Connect 키" "$W $ASC_KEY_ID"; [[ -n "$ASC_TEAM_ID" ]] && row "Apple 팀" "$ASC_TEAM_ID" || true )
  else
    row "App Store Connect 키" "없음"
  fi

  if [[ -f "$K/play.json" ]]; then P="$K/play.json"; W="이 게임"; elif [[ -f ~/private_keys/play-service-account.json ]]; then P=~/private_keys/play-service-account.json; W="맥 기본"; else P=""; fi
  if [[ -n "$P" ]]; then
    row "Google Play 키" "$W $(python3 -I -c 'import json,sys;print(json.load(open(sys.argv[1])).get("client_email",""))' "$P" 2>/dev/null)"
  else
    row "Google Play 키" "없음"
  fi

  ids=$(identities | grep "^Apple Distribution" || true)
  if [[ -n "$ids" ]]; then print -r -- "$ids" | while IFS= read -r id; do row "Apple 배포 인증서" "$id"; done; else row "Apple 배포 인증서" "없음"; fi
  ;;

check-asc)
  E=$2; [[ -f "$E" ]] || { echo "키 파일 없음: $E" >&2; exit 2; }
  tok=$(ASC_ENV="$E" zsh "$BIN/asc_token.sh") || { echo "== App Store Connect 키로 서명하지 못함 — .p8 파일을 확인하세요" >&2; exit 1; }
  code=$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $tok" "https://api.appstoreconnect.apple.com/v1/apps?limit=1")
  case $code in
    200) echo "== App Store Connect 키 확인";;
    401) echo "== App Store Connect 가 키를 거절함 — 키 ID·Issuer ID·.p8 파일이 한 키의 것인지 확인하세요" >&2; exit 1;;
    403) echo "== 키 권한 부족 — App Store Connect 에서 앱 관리 이상의 역할로 만든 키가 필요합니다" >&2; exit 1;;
    *) echo "== App Store Connect 확인 실패 (HTTP $code)" >&2; exit 1;;
  esac
  ;;

import-cert)
  P12=$2; PWF=$3
  [[ -f "$P12" && -f "$PWF" ]] || { echo "사용법: keys.sh import-cert <file.p12> <password-file>" >&2; exit 2; }
  mkdir -p ~/private_keys; chmod 700 ~/private_keys
  if [[ ! -f "$KC" ]]; then
    [[ -f "$KCPW" ]] || (umask 077; openssl rand -hex 24 > "$KCPW")
    security create-keychain -p "$(cat "$KCPW")" build.keychain
    echo "== 빌드 키체인을 만듦"
  fi
  [[ -f "$KCPW" ]] || { echo "== 빌드 키체인 비밀번호 파일이 없음: $KCPW" >&2; exit 2; }
  security unlock-keychain -p "$(cat "$KCPW")" "$KC"
  security set-keychain-settings -t 7200 "$KC"
  before=$(identities | wc -l | tr -d ' '); dup=0
  # security takes the .p12 password only as an argument; it shows in this Mac's process list while it runs.
  out=$(security import "$P12" -k "$KC" -f pkcs12 -P "$(cat "$PWF")" -T /usr/bin/codesign -T /usr/bin/security -T /usr/bin/productbuild 2>&1) || {
    if print -r -- "$out" | grep -qi "already exists"; then echo "== 이미 등록된 인증서"; dup=1
    else print -r -- "$out" >&2; echo "== 인증서를 넣지 못함 — .p12 파일과 비밀번호를 확인하세요" >&2; exit 1; fi
  }
  security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$(cat "$KCPW")" "$KC" >/dev/null
  after=$(identities | wc -l | tr -d ' ')
  # 개인 키 없는 .p12 는 가져오기가 성공해도 서명 인증서가 늘지 않는다.
  (( after > before || dup )) || { echo "== 서명 인증서가 들어가지 않음 — 개인 키가 든 .p12 인지 확인하세요" >&2; exit 1; }
  echo "== 인증서 $((after - before))개 추가"
  identities | sed 's/^/서명 인증서: /'
  ;;

*) echo "사용법: keys.sh status <game> | check-asc <asc.env> | import-cert <file.p12> <password-file>" >&2; exit 2;;
esac
