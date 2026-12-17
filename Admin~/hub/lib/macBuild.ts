// 맥 빌드 연결 값 — 마스터가 콘솔 「트루베이스 설정」에서 넣고, 유니티 「맥에서 빌드」가 받아 간다.
// meta 표의 줄 하나(JSON)에 둔다. 비밀번호·접속 키는 받지 않는다 — ssh 키는 PC 마다 따로 있다.
import { macBuildProblem, type MacBuildField, type MacBuildValue } from '../../src/lib/macBuild'
import { HubError, type D1Database } from './core'
import { AdminError, verifyGeneratorToken } from './projects'

const META_KEY = 'mac_build'
const FIELDS: MacBuildField[] = ['host', 'user', 'command']

export type MacBuildStored = MacBuildValue & { updatedAt: string | null; updatedBy: string | null }

function clean(raw: Record<string, unknown>): MacBuildValue {
  const out = { host: '', user: '', command: '' }
  for (const f of FIELDS) {
    const v = typeof raw[f] === 'string' ? raw[f].trim() : ''
    const problem = macBuildProblem(f, v)
    if (problem) throw new HubError(problem, 400)
    out[f] = v
  }
  return out
}

export async function getMacBuild(db: D1Database): Promise<MacBuildStored | null> {
  const row = await db.prepare('select value from meta where key = ?').bind(META_KEY).first<{ value: string }>()
  return row ? (JSON.parse(row.value) as MacBuildStored) : null
}

export async function setMacBuild(db: D1Database, params: Record<string, unknown>, by: string): Promise<MacBuildStored> {
  const value: MacBuildStored = { ...clean(params), updatedAt: new Date().toISOString(), updatedBy: by }
  await db
    .prepare('insert into meta (key, value) values (?, ?) on conflict (key) do update set value = excluded.value')
    .bind(META_KEY, JSON.stringify(value))
    .run()
  return value
}

export async function clearMacBuild(db: D1Database): Promise<null> {
  await db.prepare('delete from meta where key = ?').bind(META_KEY).run()
  return null
}

/**
 * 에디터용. 그 프로젝트의 생성기 토큰이면 준다 — 토큰은 이 저장소가 확인할 수 없어 그 프로젝트 서버에 묻는다.
 * 주소는 프로젝트 목록에 있는 것만 부른다(verifyGeneratorToken). 아직 안 넣었으면 null.
 */
export async function macBuildForEditor(db: D1Database, projectUrl: string, token: string): Promise<MacBuildValue | null> {
  try {
    await verifyGeneratorToken(projectUrl, token)
  } catch (e) {
    if (!(e instanceof AdminError)) throw e
    // 틀린 토큰(401)·운영자에서 빠짐(403)·모르는 주소(404)는 사유 그대로. 그 밖은 프로젝트 서버 쪽 문제다.
    throw new HubError(e.message, [401, 403, 404].includes(e.status) ? e.status : 503)
  }
  const stored = await getMacBuild(db)
  // 저장된 값도 다시 본다 — 저장소에 손으로 넣은 값이 검사를 건너뛰고 ssh 까지 가지 않게.
  return stored && clean(stored)
}
