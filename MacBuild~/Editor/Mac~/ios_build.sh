#!/bin/zsh
# iOS: Unity Xcode project -> archive -> ipa [-> App Store Connect upload]
# Usage: ios_build.sh <xcode_project_dir> [--upload] [--build N] [--team TEAMID]
#  - App (bundle ID, version) is read from the Xcode project, so any game works.
#  - One build at a time on this Mac: a later call waits for the earlier one.
#  - The project folder is snapshotted (APFS clone) at start, so a new transfer
#    into the same folder during a build does not affect it.
#  - BUILD_LOCK_HELD=1 (set by build.sh): caller holds the lock and owns the folder;
#    no snapshot, no locking, build the folder in place.
#  - App Store Connect key: $ASC_ENV (set by build.sh for a game with its own key) or ~/private_keys/asc.env.
#  - Team: --team, else ASC_TEAM_ID in that key file, else teamID in ~/Project/BuildOut/ExportOptions.plist.
#  - Signing certificates: build keychain (keys.sh import-cert), its password in ~/private_keys/build-keychain.pw.
set -eo pipefail
SRC=""; UPLOAD=0; BUILD=""; TEAM=""
while (( $# )); do case "$1" in
  --upload) UPLOAD=1;; --build) BUILD="$2"; shift;; --team) TEAM="$2"; shift;; *) SRC="$1";; esac; shift; done
SRC="${SRC:A}"
[[ -d "$SRC/Unity-iPhone.xcodeproj" ]] || { echo "Xcode 프로젝트 폴더가 아님: $SRC" >&2; exit 2; }
BIN="${0:A:h}"; ROOT=~/Project/BuildOut; LOGROOT=~/Project/BuildLogs
KC=~/Library/Keychains/build.keychain-db; KCPW=~/private_keys/build-keychain.pw
ENVF=${ASC_ENV:-$HOME/private_keys/asc.env}
[[ -f "$ENVF" ]] || { echo "== App Store Connect 키 없음 — 맥에서 빌드 창의 업로드 키 등록에서 등록하세요" >&2; exit 2; }
source "$ENVF"
[[ -z "$TEAM" ]] && TEAM=${ASC_TEAM_ID:-}
[[ -z "$TEAM" && -f "$ROOT/ExportOptions.plist" ]] && TEAM=$(/usr/libexec/PlistBuddy -c "Print :teamID" "$ROOT/ExportOptions.plist" 2>/dev/null || true)
[[ -n "$TEAM" ]] || { echo "== Apple 팀 ID 없음 — 게임 빌드 설정이나 업로드 키 등록에 넣으세요" >&2; exit 2; }
[[ -f "$KC" && -f "$KCPW" ]] || { echo "== Apple 배포 인증서 없음 — 맥에서 빌드 창의 업로드 키 등록에서 등록하세요" >&2; exit 2; }
JOB="$ROOT/.jobs/$$"; HELD=${BUILD_LOCK_HELD:-0}
source "$BIN/lock.sh"
mkdir -p "$ROOT/.jobs" "$LOGROOT"
# Remove snapshots left by builds that were killed outright.
for d in "$ROOT"/.jobs/*(N/); do kill -0 "${d:t}" 2>/dev/null || rm -rf "$d"; done

# The signing key is in both the login keychain and KC, and codesign takes the first one on the search list.
# With the screen locked the login keychain is locked too -> errSecInternalComponent. So KC goes first during a build.
keychain_order() { # first|restore
  local -a others; others=(${(f)"$(security list-keychains -d user | sed -e 's/^ *"//' -e 's/"$//')"}); others=(${others:#$KC})
  [[ "$1" == first ]] && security list-keychains -d user -s "$KC" $others || security list-keychains -d user -s $others
}
KC_FIRST=0
cleanup() {
  (( KC_FIRST )) && { keychain_order restore || true; KC_FIRST=0; }
  (( HELD )) || rm -rf "$JOB"
  build_unlock
}
trap cleanup EXIT
trap 'rc=$?; cleanup; trap - EXIT; exit $rc' ZERR   # zsh skips EXIT trap on errexit
trap 'trap "" PIPE INT TERM HUP; cleanup; { echo "== 취소됨"; } 2>/dev/null || true; exit 130' INT TERM HUP

if (( HELD )); then
  JOB="$SRC"
else
  # 1) Snapshot the project right away (instant clone on APFS).
  echo "== 프로젝트 복사"
  cp -cR "$SRC" "$JOB" 2>/dev/null || { rm -rf "$JOB"; cp -R "$SRC" "$JOB"; }
  # 2) One build at a time.
  build_lock "앱 확인 중"
fi

# 3) Read the app from the project.
SETTINGS=$(xcodebuild -showBuildSettings -project "$JOB/Unity-iPhone.xcodeproj" -target Unity-iPhone -configuration Release 2>/dev/null)
BUNDLE=$(print -r -- "$SETTINGS" | awk -F' = ' '/^ *PRODUCT_BUNDLE_IDENTIFIER = /{print $2; exit}')
APPVER=$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "$JOB/Info.plist" 2>/dev/null || true)
[[ -n "$BUNDLE" ]] || { echo "번들 ID를 읽지 못함" >&2; exit 1; }
(( HELD )) || build_lock_label "$BUNDLE"
OUT="$ROOT/$BUNDLE"; LOG="$LOGROOT/$BUNDLE"; mkdir -p "$OUT" "$LOG"
echo "== 앱 $BUNDLE ${APPVER:+(버전 $APPVER)}"

# Build number: max(App Store Connect + 1, last local + 1) so back-to-back builds don't collide.
if [[ -z "$BUILD" ]]; then
  BUILD=$(zsh "$BIN/asc_builds.sh" next "$BUNDLE")
  last=$(cat "$OUT/last_build" 2>/dev/null || echo 0)
  (( last + 1 > BUILD )) && BUILD=$((last + 1))
fi
echo "== 빌드 번호 $BUILD"

# Fixed work path per app (keeps Xcode's build cache between builds).
if (( HELD )); then WORK="$SRC"; else WORK="$OUT/xcode"; rm -rf "$WORK"; mv "$JOB" "$WORK"; fi

AUTH=(-allowProvisioningUpdates -authenticationKeyPath "$ASC_KEY_PATH" -authenticationKeyID "$ASC_KEY_ID" -authenticationKeyIssuerID "$ASC_ISSUER_ID")

echo "== 키체인 열기"
security unlock-keychain -p "$(cat "$KCPW")" "$KC"
security set-keychain-settings -t 7200 "$KC"
KC_FIRST=1; keychain_order first

cd "$WORK"
# CocoaPods: a Mac Unity build runs pod install and links Pods_*; then the workspace must be built.
if [[ ! -d Unity-iPhone.xcworkspace ]] && grep -q "^ *pod " Podfile 2>/dev/null; then
  echo "== CocoaPods 설치"; pod install --repo-update > "$LOG/pod.log" 2>&1 || { tail -20 "$LOG/pod.log"; exit 1; }
fi
if [[ -d Unity-iPhone.xcworkspace ]]; then
  [[ -d Pods ]] || { echo "== CocoaPods 설치"; pod install > "$LOG/pod.log" 2>&1 || { tail -20 "$LOG/pod.log"; exit 1; }; }
  PROJ=(-workspace Unity-iPhone.xcworkspace)
else
  PROJ=(-project Unity-iPhone.xcodeproj)
fi
echo "== 패키지 받기"
xcodebuild -resolvePackageDependencies "${PROJ[@]}" -scheme Unity-iPhone > "$LOG/resolve.log" 2>&1

echo "== 아카이브 (약 5분)"
ARC="$OUT/app.xcarchive"; rm -rf "$ARC"
xcodebuild archive "${PROJ[@]}" -scheme Unity-iPhone -configuration Release \
  -destination generic/platform=iOS -archivePath "$ARC" \
  CURRENT_PROJECT_VERSION="$BUILD" DEVELOPMENT_TEAM="$TEAM" CODE_SIGN_STYLE=Automatic \
  OTHER_CODE_SIGN_FLAGS="--keychain $KC" "${AUTH[@]}" > "$LOG/archive.log" 2>&1 \
  || { grep -E "error:|errSec|^Command .* failed" "$LOG/archive.log" | head -20 || true; echo "== 실패: 로그 $LOG/archive.log"; exit 1; }

echo "== 내보내기"
EXP="$OUT/ExportOptions.plist"
cp "$BIN/ExportOptions.plist" "$EXP"
/usr/libexec/PlistBuddy -c "Add :teamID string $TEAM" "$EXP"
rm -rf "$OUT/ipa"
xcodebuild -exportArchive -archivePath "$ARC" -exportPath "$OUT/ipa" \
  -exportOptionsPlist "$EXP" "${AUTH[@]}" > "$LOG/export.log" 2>&1 \
  || { tail -20 "$LOG/export.log"; echo "== 실패: 로그 $LOG/export.log"; exit 1; }
IPA=$(ls "$OUT"/ipa/*.ipa)
V=$(/usr/libexec/PlistBuddy -c "Print :ApplicationProperties:CFBundleVersion" "$ARC/Info.plist")
[[ "$V" == "$BUILD" ]] || { echo "빌드 번호 불일치: $V != $BUILD" >&2; exit 1; }
echo "== IPA: $IPA ($(du -h "$IPA" | cut -f1), 빌드 $V)"

if (( UPLOAD )); then
  echo "== 업로드"
  # altool finds AuthKey_<id>.p8 by folder only; point it at this key's folder.
  API_PRIVATE_KEYS_DIR="${ASC_KEY_PATH:h}" xcrun altool --upload-app -f "$IPA" -t ios --apiKey "$ASC_KEY_ID" --apiIssuer "$ASC_ISSUER_ID" > "$LOG/upload.log" 2>&1 \
    || { tail -20 "$LOG/upload.log"; echo "== 실패: 로그 $LOG/upload.log"; exit 1; }
  echo "$BUILD" > "$OUT/last_build"
  grep -i "UPLOAD SUCCEEDED\|Delivery UUID" "$LOG/upload.log" || true
  echo "== 업로드 완료 (처리 상태: zsh $BIN/asc_builds.sh list $BUNDLE)"
else
  echo "== 업로드 생략 (--upload 로 올림)"
fi
echo "== 완료"
