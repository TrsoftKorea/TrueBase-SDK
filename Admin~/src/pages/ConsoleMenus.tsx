import { useEffect, useRef, useState } from 'react'
import { callAdmin } from '../lib/api'
import type { ProjectTarget } from '../lib/projectTarget'
import { HIDEABLE_MENUS, NAV_SECTIONS, SINGLE_ITEMS } from '../lib/navMenu'
import { own } from '../lib/own'
import { Button } from '../components/ui/Button'
import { CardHeader, GroupBox, WhiteCard } from '../components/ui/Card'
import { Switch } from '../components/ui/Switch'
import type { ConsoleSettings } from './Settings'

const GROUPS = [{ label: '단독 메뉴', items: SINGLE_ITEMS }, ...NAV_SECTIONS]

/** 설정 › 일반 › 메뉴 — 이 프로젝트의 사이드바에서 안 쓰는 메뉴를 숨긴다. 화면 표시만 바뀌고 기능은 그대로다. */
export default function ConsoleMenusCard({
  target,
  current,
  onSaved,
  report,
}: {
  target: ProjectTarget
  current: ConsoleSettings | null
  onSaved: (s: ConsoleSettings) => void
  report: (e: unknown, fallback: string) => void
}) {
  const [hidden, setHidden] = useState<ReadonlySet<string>>(new Set())
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const filled = useRef(false)

  // 지금 없는 메뉴의 주소가 저장돼 있으면 여기서 빠지고, 저장할 때 서버에서도 정리된다.
  const stored = (current?.hidden_menus ?? []).filter((m) => own(HIDEABLE_MENUS, m) !== undefined)
  useEffect(() => {
    if (!current) { filled.current = false; setSaved(false); return }
    if (filled.current) return
    filled.current = true
    setHidden(new Set(stored))
    // eslint-disable-next-line react-hooks/exhaustive-deps -- 서버 값은 처음 받을 때만 채운다
  }, [current])

  const changed = !!current && (hidden.size !== stored.length || stored.some((m) => !hidden.has(m)))
  const locked = !current || saving

  const setMany = (menus: string[], show: boolean) => {
    setHidden((prev) => {
      const next = new Set(prev)
      for (const m of menus) { if (show) next.delete(m); else next.add(m) }
      return next
    })
    setSaved(false)
  }

  const save = async () => {
    setSaving(true)
    setSaved(false)
    try {
      onSaved(await callAdmin<ConsoleSettings>(target, 'settings.setConsoleMenus', { hiddenMenus: [...hidden] }))
      setSaved(true)
    } catch (e: unknown) {
      report(e, '메뉴를 저장하지 못했습니다.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <WhiteCard className="p-5 space-y-5">
      <CardHeader
        title="메뉴"
        description="이 프로젝트에서 안 쓰는 메뉴를 숨깁니다. 빨간 숫자가 뜬 메뉴는 숨겨도 그동안 보입니다."
      />

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
        {GROUPS.map((g) => {
          const menus = g.items.map((it) => it.to)
          const anyShown = menus.some((m) => !hidden.has(m))
          return (
            <GroupBox
              key={g.label}
              title={g.label}
              actions={
                <Button size="sm" onClick={() => setMany(menus, !anyShown)} disabled={locked}>
                  {anyShown ? '모두 숨기기' : '모두 보이기'}
                </Button>
              }
            >
              <div className="py-1">
                {g.items.map((it) => (
                  <div key={it.to} className="flex items-center justify-between gap-3 px-4 py-1.5">
                    <span className={`text-sm whitespace-nowrap ${hidden.has(it.to) ? 'text-neutral-500' : 'text-neutral-800'}`}>{it.label}</span>
                    <Switch value={!hidden.has(it.to)} onChange={(v) => setMany([it.to], v)} disabled={locked} label={`${it.label} 보이기`} />
                  </div>
                ))}
              </div>
            </GroupBox>
          )
        })}
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <Button variant="primary" onClick={() => void save()} disabled={locked || !changed}>
          저장
        </Button>
        {saved && <span className="text-sm text-green-600 whitespace-nowrap">저장했습니다.</span>}
      </div>
    </WhiteCard>
  )
}
