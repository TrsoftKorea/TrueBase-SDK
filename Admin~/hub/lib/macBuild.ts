// 맥 빌드 연결 값 — 마스터가 콘솔 「트루베이스 설정」에서 넣고, 유니티 「맥에서 빌드」가 받아 간다.
// meta 표의 줄 하나(JSON)에 둔다. 비밀번호·접속 키는 받지 않는다 — ssh 키는 PC 마다 따로 있다.
import { macBuildProblem, type MacBuildField, type MacBuildValue } from '../../src/lib/macBuild'
import { HubError, randomToken, sha256Hex, type D1Database } from './core'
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

// ── 맥 빌드 토큰 ── 트루베이스를 안 쓰는 게임의 맥 빌드 창(별도 패키지)이 생성기 토큰 대신 낸다. 모든 게임이 함께 쓴다.
// 원문은 발급 응답에서 한 번만 돌려주고 해시만 둔다. 256비트 무작위라 맞혀 보기 제한은 두지 않는다.
const KEY_PREFIX = 'tbmac_'
const KEY_NAME_MAX = 40

export type MacBuildKey = { id: string; name: string; createdAt: string; createdBy: string | null; lastUsedAt: string | null }

export async function listMacBuildKeys(db: D1Database): Promise<MacBuildKey[]> {
  const { results } = await db
    .prepare(`select id, name, created_at as createdAt, created_by as createdBy, last_used_at as lastUsedAt
              from mac_build_keys order by created_at desc`)
    .all<MacBuildKey>()
  return results
}

export async function issueMacBuildKey(db: D1Database, rawName: unknown, by: string): Promise<MacBuildKey & { key: string }> {
  const name = typeof rawName === 'string' ? rawName.trim() : ''
  if (!name) throw new HubError('이름을 넣어 주세요.', 400)
  if (name.length > KEY_NAME_MAX) throw new HubError(`이름은 ${KEY_NAME_MAX}자까지 넣습니다.`, 400)
  const key = `${KEY_PREFIX}${randomToken(32)}`
  const row: MacBuildKey = { id: randomToken(12), name, createdAt: new Date().toISOString(), createdBy: by, lastUsedAt: null }
  await db
    .prepare('insert into mac_build_keys (id, name, key_hash, created_at, created_by) values (?, ?, ?, ?, ?)')
    .bind(row.id, row.name, await sha256Hex(key), row.createdAt, row.createdBy)
    .run()
  return { ...row, key }
}

export async function revokeMacBuildKey(db: D1Database, id: string): Promise<null> {
  const gone = await db.prepare('delete from mac_build_keys where id = ? returning id').bind(id).first<{ id: string }>()
  if (!gone) throw new HubError('토큰을 찾지 못했습니다.', 404)
  return null
}

/** 맥 빌드 창용. 살아 있는 토큰이면 맥 연결 값을(안 넣었으면 null), 아니면 401. 쓸 때마다 마지막 사용 시각을 남긴다. */
export async function macBuildForKey(db: D1Database, key: string): Promise<MacBuildValue | null> {
  const used = key.startsWith(KEY_PREFIX)
    ? await db
      .prepare('update mac_build_keys set last_used_at = ? where key_hash = ? returning id')
      .bind(new Date().toISOString(), await sha256Hex(key))
      .first<{ id: string }>()
    : null
  if (!used) throw new HubError('맥 빌드 토큰이 맞지 않거나 폐기됐습니다.', 401)
  const stored = await getMacBuild(db)
  return stored && clean(stored)
}
