import { useSyncExternalStore } from 'react'
import { callAdmin } from './api'
import { HIDEABLE_MENUS } from './navMenu'
import { own } from './own'
import type { ProjectTarget } from './projectTarget'

// 프로젝트마다 사이드바에서 숨긴 메뉴(주소 목록). 각 게임 DB 에 저장되고, 다음에 열 때 숨긴 메뉴가 잠깐 비치지 않도록
// 마지막 값을 브라우저에 기억해 둔다. 서버에서 못 받으면 전부 보인다 — 숨겨서 일을 놓치는 쪽이 더 나쁘다.
// 로그인 전 공개 응답(auth.consoleLook)에는 싣지 않는다 — 사이드바는 로그인한 뒤에만 나온다.
const STORAGE_KEY = 'tb_hidden_menus'
const NONE: readonly string[] = []

type Hidden = Partial<Record<ProjectTarget, readonly string[]>>

/** 지금 있는 메뉴만 남긴다 — 없어진 메뉴의 주소가 저장돼 있어도 무시하고, 다음 저장 때 빠진다. */
const known = (v: unknown): readonly string[] =>
  Array.isArray(v) ? v.filter((m): m is string => typeof m === 'string' && own(HIDEABLE_MENUS, m) !== undefined) : NONE

function load(): Hidden {
  try {
    const parsed: unknown = JSON.parse(window.localStorage.getItem(STORAGE_KEY) ?? '{}')
    if (parsed === null || typeof parsed !== 'object') return {}
    return Object.fromEntries(Object.entries(parsed).map(([k, v]) => [k, known(v)])) as Hidden
  } catch {
    return {}
  }
}

let hidden: Hidden = load()
// 마지막으로 정한 순서 — 저장한 뒤 늦게 온 조회 응답이 방금 저장한 값을 덮지 않게.
let seq = 0
const listeners = new Set<() => void>()

function update(target: ProjectTarget, menus: readonly string[], remember: boolean) {
  hidden = { ...hidden, [target]: menus }
  if (remember) {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(hidden))
    } catch {
      // 저장이 막힌 브라우저면 이번 실행 동안만 기억한다.
    }
  }
  listeners.forEach((l) => l())
}

/** 서버가 준 값(조회·저장 응답)을 화면에 바로 반영한다. 옛 서버는 값을 안 준다 — 전부 보인다. */
export function setHiddenMenus(target: ProjectTarget, menus: unknown) {
  seq++
  update(target, known(menus), true)
}

/** 프로젝트에 들어올 때 서버 값을 받는다. 못 받으면 이번에만 전부 보이고 기억해 둔 값은 남긴다. */
export async function refreshHiddenMenus(target: ProjectTarget): Promise<void> {
  const mine = ++seq
  try {
    const s = await callAdmin<{ hidden_menus?: unknown }>(target, 'settings.getConsole')
    if (mine === seq) update(target, known(s.hidden_menus), true)
  } catch {
    if (mine === seq) update(target, NONE, false)
  }
}

export function useHiddenMenus(target: ProjectTarget): readonly string[] {
  return useSyncExternalStore(
    (l) => {
      listeners.add(l)
      return () => listeners.delete(l)
    },
    () => hidden[target] ?? NONE,
  )
}
