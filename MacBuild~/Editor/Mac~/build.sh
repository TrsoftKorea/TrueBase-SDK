#!/bin/zsh
# Release build on this Mac from a pushed commit: git -> Unity -> (iOS: Xcode/archive/TestFlight | Android: aab/apk -> Play)
# Shipped in the TrueBase Mac Build package (Editor/Mac~). Its 맥에서 빌드 window installs a newer copy here by itself
# (VERSION in this folder) — edit the package copy, not this one.
# Usage: build.sh --platform ios|android --repo URL [--commit SHA|branch] [--upload] [--build N]
#                 [--store google|onestore] [--format aab|apk]
#   --commit   default origin/main. --upload: iOS -> App Store Connect, Android google aab -> Play internal track.
#   --build    iOS build number / Android versionCode (default: store's last + 1).
#   Android defaults: --store google --format aab. onestore: file only (no upload); format defaults to apk.
#   --repo     git URL of the game. Each repo gets its own folder ~/Project/BuildOut/games/<name>/
#              (src + Unity Library cache, android outputs, optional build.conf).
# Upload keys per game (registered from the 맥에서 빌드 window): ~/.truebase/keys/<name>/{asc.env, play.json} -> ASC_ENV, PLAY_KEY.
#              Missing -> this Mac's defaults (~/private_keys/asc.env, ~/private_keys/play-service-account.json).
# Unity: the version in the commit's ProjectSettings/ProjectVersion.txt, from /Applications/Unity/Hub/Editor/<ver>[-x86_64],
#        one that runs on this CPU and has the platform module. Missing -> installed with ~/.unity/bin/unity (Unity CLI,
#        changeset from m_EditorVersionWithRevision, accepts module EULAs), log $LOG/unity-install.log.
# Per-game build.conf (zsh, optional): IOS_METHOD, ANDROID_METHOD (Unity -executeMethod), SIGNING (file that must exist
#        for Android), TEAM (Apple team). Defaults: the package's TrueBase.Editor.MacBuild.MacBuildEntry.* and
#        SIGNING=~/.truebase/signing/<game>.json {"keystorePass","aliasPass","keystorePath"(optional)}, passed as -signing.
#        The game repo's ProjectSettings/TrueBaseMacBuild.json {iosMethod, androidMethod, appleTeam} wins over build.conf.
# Output: ~/Project/BuildOut/<bundle>/ (ipa) or ~/Project/BuildOut/games/<name>/android/<store>/ (aab|apk); logs ~/Project/BuildLogs/.
# Last lines: "== IPA: <path> ..." or "== 파일: <path> ...", then "== 완료" on success.
# Exit: 0 ok, 1 failed, 2 bad args / missing key or signing file, 130 cancelled.
set -eo pipefail
PLATFORM=""; COMMIT=origin/main; UPLOAD=0; BUILD=""; STORE=google; FORMAT=""; REPO=""
while (( $# )); do case "$1" in
  --platform) PLATFORM="$2"; shift;; --commit) COMMIT="$2"; shift;; --upload) UPLOAD=1;;
  --build) BUILD="$2"; shift;; --store) STORE="$2"; shift;; --format) FORMAT="$2"; shift;; --repo) REPO="$2"; shift;;
  *) echo "모르는 인자: $1" >&2; exit 2;; esac; shift; done
[[ "$PLATFORM" == (ios|android) ]] || { echo "--platform ios|android 필요" >&2; exit 2; }
[[ -n "$REPO" ]] || { echo "--repo 필요" >&2; exit 2; }
[[ "$STORE" == (google|onestore) ]] || { echo "--store google|onestore" >&2; exit 2; }
[[ -z "$FORMAT" ]] && { [[ "$STORE" == google ]] && FORMAT=aab || FORMAT=apk; }
[[ "$FORMAT" == (aab|apk) ]] || { echo "--format aab|apk" >&2; exit 2; }

BIN="${0:A:h}"; ROOT=~/Project/BuildOut; LOGROOT=~/Project/BuildLogs
# 게임 이름은 저장소 주소의 마지막 이름. 창(MacBuildProjectSection.GameNameAsync)과 같은 규칙이다.
GAME=$REPO; while [[ "$GAME" == */ ]]; do GAME=${GAME%/}; done; GAME=${GAME##*[/:]}; [[ "${GAME:l}" == *.git ]] && GAME=${GAME%????}
[[ "$GAME" =~ '^[A-Za-z0-9_-][A-Za-z0-9._-]*$' ]] || { echo "--repo 가 이상함: $REPO" >&2; exit 2; }
GDIR="$ROOT/games/$GAME"; SRC="$GDIR/src"
IOS_METHOD=TrueBase.Editor.MacBuild.MacBuildEntry.Ios; ANDROID_METHOD=TrueBase.Editor.MacBuild.MacBuildEntry.Android
SIGNING="$HOME/.truebase/signing/$GAME.json"; TEAM=""
KEYS="$HOME/.truebase/keys/$GAME"
[[ -f "$KEYS/asc.env" ]] && export ASC_ENV="$KEYS/asc.env"
[[ -f "$KEYS/play.json" ]] && export PLAY_KEY="$KEYS/play.json"
[[ -f "$GDIR/build.conf" ]] && source "$GDIR/build.conf"
source "$BIN/lock.sh"
CHILD=""
cleanup() {
  [[ -n "$CHILD" ]] && kill -TERM "$CHILD" 2>/dev/null && sleep 2 && kill -KILL "$CHILD" 2>/dev/null
  pkill -KILL -f "Unity.*-projectPath $SRC" 2>/dev/null || true
  build_unlock
}
trap cleanup EXIT
trap 'rc=$?; cleanup; trap - EXIT; exit $rc' ZERR   # zsh skips EXIT trap on errexit
trap 'trap "" PIPE INT TERM HUP; cleanup; { echo "== 취소됨"; } 2>/dev/null || true; exit 130' INT TERM HUP
run() { "$@" & CHILD=$!; wait $CHILD; local rc=$?; CHILD=""; return $rc; }   # child killable on cancel

build_lock "$PLATFORM 준비 중"
mkdir -p "$LOGROOT" "$GDIR"; LOG="$LOGROOT/$GAME-$PLATFORM-$(date +%m%d-%H%M)"; mkdir -p "$LOG"

# 1) Source at the requested commit, clean (Library kept for speed).
echo "== 소스 받기 ($GAME $COMMIT)"
[[ -d "$SRC/.git" ]] || git clone -q --no-checkout "$REPO" "$SRC"
cd "$SRC"
git remote set-url origin "$REPO"
git fetch -q --prune origin
SHA=$(git rev-parse --verify -q "$COMMIT^{commit}" || git rev-parse --verify -q "origin/$COMMIT^{commit}") \
  || { echo "커밋을 찾지 못함: $COMMIT" >&2; exit 2; }
# Big files kept in Git LFS need git-lfs here; without it checkout fails half-way.
if git show "$SHA:.gitattributes" 2>/dev/null | grep -q "filter=lfs" && ! git lfs version >/dev/null 2>&1; then
  echo "== git-lfs 설치 필요 (이 저장소는 큰 파일을 Git LFS 로 둡니다)" >&2; exit 2
fi
git checkout -q -f --detach "$SHA"; git reset -q --hard "$SHA"; git clean -q -ffd
echo "== 커밋 $(git log -1 --format='%h %s' | cut -c1-80)"
# Per-game settings committed in the game repo (맥에서 빌드 › 게임 빌드 설정) win over build.conf.
GCFG=ProjectSettings/TrueBaseMacBuild.json
if [[ -f "$GCFG" ]]; then
  CFG=$(/usr/bin/python3 -I -c 'import json,sys
d=json.load(open(sys.argv[1],encoding="utf-8-sig"))
for k in ("iosMethod","androidMethod","appleTeam"): print(k, str(d.get(k) or "").strip())' "$GCFG") \
    || { echo "== 게임 빌드 설정을 읽지 못함: $GCFG" >&2; exit 2; }
  while read -r K V; do
    [[ -z "$V" ]] && continue
    case $K in
      iosMethod|androidMethod) [[ "$V" =~ '^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+$' ]] \
        || { echo "== 게임 빌드 설정의 빌드 함수 이름이 틀림: $V" >&2; exit 2; } ;;
      appleTeam) [[ "$V" =~ '^[A-Z0-9]{10}$' ]] || { echo "== 게임 빌드 설정의 Apple 팀 ID 가 틀림: $V" >&2; exit 2; } ;;
    esac
    case $K in iosMethod) IOS_METHOD=$V;; androidMethod) ANDROID_METHOD=$V;; appleTeam) TEAM=$V;; esac
  done <<< "$CFG"
  echo "== 게임 빌드 설정: iOS $IOS_METHOD · Android $ANDROID_METHOD${TEAM:+ · 팀 $TEAM}"
fi
build_lock_label "$GAME $PLATFORM ${SHA:0:8}"

# 2) Unity version from the project; must run on this CPU and have the platform module.
UVER=$(awk '/^m_EditorVersion:/{print $2}' ProjectSettings/ProjectVersion.txt 2>/dev/null)
[[ -n "$UVER" ]] || { echo "유니티 프로젝트가 아님 (ProjectVersion.txt 없음)" >&2; exit 2; }
[[ "$PLATFORM" == ios ]] && { MODULE=iOSSupport; MODNAME=iOS; } || { MODULE=AndroidPlayer; MODNAME=Android; }
UNITY=""; ARCH=$(uname -m); HAS_EDITOR=0
find_unity() {
  UNITY=""; HAS_EDITOR=0
  for d in /Applications/Unity/Hub/Editor/$UVER-$ARCH /Applications/Unity/Hub/Editor/$UVER; do
    b="$d/Unity.app/Contents/MacOS/Unity"
    [[ -x "$b" ]] && lipo -archs "$b" 2>/dev/null | grep -qw "$ARCH" || continue
    HAS_EDITOR=1
    [[ -d "$d/PlaybackEngines/$MODULE" || -d "$d/Unity.app/Contents/PlaybackEngines/$MODULE" ]] || continue
    UNITY="$b"; return 0
  done
  return 1
}
if ! find_unity; then
  # Not here yet: install the editor (or just the platform module) with the Unity CLI. First time only, can take tens of minutes.
  UCLI=~/.unity/bin/unity
  [[ -x $UCLI ]] || { echo "== 유니티 $UVER ($MODNAME 모듈, $ARCH) 설치 필요 — 설치 도구 없음: $UCLI" >&2; exit 2; }
  [[ "$PLATFORM" == ios ]] && MOD=ios || MOD=android
  CS=$(awk '/^m_EditorVersionWithRevision:/{gsub(/[()]/,"",$3); print $3}' ProjectSettings/ProjectVersion.txt)
  build_lock_label "$GAME 유니티 $UVER 설치"
  if (( HAS_EDITOR )); then
    echo "== 유니티 $UVER 에 $MODNAME 모듈 설치 (처음 한 번, 수십 분)"
    run $UCLI install-modules --editor-version "$UVER" -a "$ARCH" -m "$MOD" --cm --accept-eula -y > "$LOG/unity-install.log" 2>&1 || ICODE=$?
  else
    echo "== 유니티 $UVER 설치 ($MODNAME 모듈, 처음 한 번, 수십 분)"
    CSARG=(); [[ -n "$CS" ]] && CSARG=(--changeset "$CS")
    run $UCLI install "$UVER" "${CSARG[@]}" -a "$ARCH" -m "$MOD" --cm --accept-eula -y > "$LOG/unity-install.log" 2>&1 || ICODE=$?
  fi
  build_lock_label "$GAME $PLATFORM ${SHA:0:8}"
  find_unity || { tail -15 "$LOG/unity-install.log"; echo "== 유니티 $UVER ($MODNAME 모듈) 설치 실패 (코드 ${ICODE:-0}, 로그 $LOG/unity-install.log)" >&2; exit 1; }
fi
echo "== 유니티 $UVER (${${UNITY%/Unity.app/*}:t})"

unity() { # method extra-args... ; log to $LOG/unity.log
  echo "== 유니티 빌드 (처음엔 가져오기로 오래 걸림, 로그 $LOG/unity.log)"
  local rc=0
  run "$UNITY" -batchmode -quit -nographics -projectPath "$SRC" -buildTarget "$1" -executeMethod "$2" "${@:3}" -logFile "$LOG/unity.log" || rc=$?
  if (( rc != 0 )); then
    grep -E "error|Error|\[CloneBuild\]|\[MacBuild\]" "$LOG/unity.log" | grep -v "^UnityEngine" | tail -15
    (( rc == 2 )) && { echo "== 서명 파일 없음${SIGNING:+: $SIGNING}"; exit 2; }
    echo "== 유니티 실패 (코드 $rc)"; exit 1
  fi
  grep -E "\[(CloneBuild|MacBuild)\] 끝" "$LOG/unity.log" | tail -1 || true
}

if [[ "$PLATFORM" == ios ]]; then
  XC="$GDIR/xcode/${GAME}_xcode"; rm -rf "$XC"; mkdir -p "${XC:h}"
  unity iOS "$IOS_METHOD" -output "$XC"
  ARGS=("$XC"); (( UPLOAD )) && ARGS+=(--upload); [[ -n "$BUILD" ]] && ARGS+=(--build "$BUILD"); [[ -n "$TEAM" ]] && ARGS+=(--team "$TEAM")
  BUILD_LOCK_HELD=1 run zsh "$BIN/ios_build.sh" "${ARGS[@]}"
  exit 0   # ios_build.sh printed "== 완료"
fi

# Android
[[ -z "$SIGNING" || -f "${~SIGNING}" ]] || { echo "== 서명 파일 없음: $SIGNING" >&2; exit 2; }
SIGNARG=(); [[ -n "$SIGNING" ]] && SIGNARG=(-signing "${~SIGNING}")
# Package from ProjectSettings (Android). onestore builds may switch it inside Unity; only google uses it here.
PKG=$(awk '/applicationIdentifier:/{f=1;next} f&&/Android:/{print $2;exit}' ProjectSettings/ProjectSettings.asset)
[[ -n "$PKG" ]] || { echo "안드로이드 패키지 이름을 읽지 못함" >&2; exit 1; }
echo "== 패키지 $PKG"
if [[ -z "$BUILD" ]]; then
  if [[ "$STORE" == google ]]; then
    BUILD=$(zsh "$BIN/play.sh" next "$PKG") || { echo "플레이 versionCode 조회 실패 (--build N 으로 직접 줄 수 있음)" >&2; exit 2; }
  else
    last=$(cat "$GDIR/android/onestore/last_build" 2>/dev/null || echo 0); BUILD=$((last + 1))
  fi
fi
echo "== versionCode $BUILD ($STORE, $FORMAT)"
OUT="$GDIR/android/$STORE"; mkdir -p "$OUT"
FILE="$OUT/$GAME-$BUILD.$FORMAT"; rm -f "$FILE"
unity Android "$ANDROID_METHOD" -format "$FORMAT" -store "$STORE" -versionCode "$BUILD" -output "$FILE" "${SIGNARG[@]}"
[[ -f "$FILE" ]] || { echo "결과 파일이 없음: $FILE" >&2; exit 1; }
echo "== 파일: $FILE ($(du -h "$FILE" | cut -f1), versionCode $BUILD)"
[[ "$STORE" == onestore ]] && echo "$BUILD" > "$OUT/last_build"

if (( UPLOAD )); then
  if [[ "$STORE" == google && "$FORMAT" == aab ]]; then
    run zsh "$BIN/play.sh" upload "$PKG" "$FILE" internal
  else
    echo "== 업로드 생략: 원스토어·apk 는 파일만 만듭니다"
  fi
else
  echo "== 업로드 생략 (--upload 로 올림)"
fi
echo "== 완료"
