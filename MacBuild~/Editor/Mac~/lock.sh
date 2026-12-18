# Shared "one build at a time" lock for this Mac. Source it, then: build_lock "<label>"; build_unlock
# A dead holder (pid gone) is cleared automatically. Waiting prints a line every 30s.
BUILD_LOCK=~/Project/BuildOut/.lock
HAVE_LOCK=0
build_lock() {
  local waited=0 owner opid
  mkdir -p "${BUILD_LOCK:h}"
  until mkdir "$BUILD_LOCK" 2>/dev/null; do
    owner=$(cat "$BUILD_LOCK/info" 2>/dev/null || true); opid=${owner%% *}
    if [[ -n "$opid" ]] && ! kill -0 "$opid" 2>/dev/null; then
      echo "== 끝난 빌드의 잠금을 치움"; rm -rf "$BUILD_LOCK"; continue
    fi
    (( waited % 30 == 0 )) && echo "== 다른 빌드 진행 중 (${owner#* }) — 끝나면 시작합니다 (${waited}초 대기)"
    sleep 5; waited=$((waited+5))
  done
  HAVE_LOCK=1
  build_lock_label "$1"
}
build_lock_label() { print -r -- "$$ $1 $(date '+%H:%M') 시작" > "$BUILD_LOCK/info"; }
build_unlock() { (( HAVE_LOCK )) && rm -rf "$BUILD_LOCK"; HAVE_LOCK=0; return 0; }
