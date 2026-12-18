// 계정을 바꾸는 순서 시험 — 사용법은 README.md.
// 시험 파일을 SDK Host 에 잠깐 넣어 플레이 모드로 돌리고 결과를 모은 뒤 지운다. 서버는 부르지 않는다(가짜 응답).
import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const HERE = path.dirname(fileURLToPath(import.meta.url))
const HOST = process.env.SDK_HOST || 'D:/Project/SDK Host'
const AGENT = path.join(HOST, 'Logs/Agent')
const DEST = path.join(HOST, 'Assets/_FlowCheck')
// min = 통과 줄의 최소 수 — 시험이 조용히 건너뛰면 걸린다. 시험을 더하면 올린다.
// 이름 = 정적 클래스 이름 = 파일 이름. 시험은 "[꼬리표] 통과|실패 …" 를 찍고 "[꼬리표] 끝 — 실패 N" 으로 끝난다.
const TESTS = [{ name: 'GuestTest', tag: '게스트시험', wait: 45, min: 80 }, { name: 'SaveMixTest', tag: '섞임시험', wait: 10, min: 30 }]

const stop = (why) => { console.error('오류: ' + why); process.exit(2) }

const statusFile = path.join(AGENT, 'status.txt')
const status = fs.existsSync(statusFile) ? fs.readFileSync(statusFile, 'utf8') : ''
if (!status || status.includes('off ') || Date.now() - fs.statSync(statusFile).mtimeMs > 60000)
  stop('SDK Host 유니티가 안 켜져 있거나 에이전트 브릿지가 꺼져 있습니다: ' + HOST)
if (!/^play: edit/m.test(status)) stop('SDK Host 가 플레이 중입니다 — 끝난 뒤 다시 돌리세요.')
if (fs.existsSync(path.join(AGENT, 'request.txt'))) stop('기다리는 다른 브릿지 명령이 있습니다.')

function batch(id, lines) {
  fs.writeFileSync(path.join(AGENT, 'request.txt'), ['id ' + id, ...lines, ''].join('\n'))
  const r = spawnSync(process.execPath, [path.join(os.homedir(), '.claude/scripts/bridge-wait.mjs'), id, '--dir', HOST], { encoding: 'utf8' })
  const file = path.join(AGENT, 'responses', id + '.txt')
  return { ok: r.status === 0, say: (r.stdout + r.stderr).trim(), text: fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : '' }
}

const stamp = Date.now().toString(36)
let failed = 0
try {
  fs.mkdirSync(DEST, { recursive: true })
  for (const t of TESTS) fs.copyFileSync(path.join(HERE, t.name + '.cs'), path.join(DEST, t.name + '.cs'))
  const run = batch('flow-' + stamp, ['refresh', 'play', ...TESTS.flatMap((t) => ['call ' + t.name + '.Run', 'wait ' + t.wait]), 'stop'])
  if (!run.ok) { failed++; console.log('배치가 끝나지 않았습니다: ' + run.say) }
  for (const line of new Set(run.text.match(/.*error CS\d+.*/g) || [])) { failed++; console.log(line.trim()) }
  for (const t of TESTS) {
    const lines = [...new Set(run.text.split(/\r?\n/).map((l) => l.trim()).filter((l) => l.startsWith('[' + t.tag + ']')))]
    const bad = lines.filter((l) => l.includes('] 실패 '))
    const end = lines.find((l) => l.includes('] 끝 '))
    const passed = lines.filter((l) => l.includes('] 통과 ')).length
    const ok = end && / 실패 0$/.test(end) && bad.length === 0 && passed >= t.min
    if (!ok) failed++
    console.log((ok ? '✔ ' : '✘ ') + t.name + ' — 통과 ' + passed + (passed < t.min ? '(최소 ' + t.min + ')' : '') + ' · 실패 ' + bad.length + (end ? '' : ' · 끝까지 못 돌았습니다'))
    for (const l of bad) console.log('   ' + l)
  }
} finally {
  fs.rmSync(DEST, { recursive: true, force: true })
  fs.rmSync(DEST + '.meta', { force: true })
  batch('flowclean-' + stamp, ['refresh'])
}
console.log(failed ? '결과: 실패' : '결과: OK')
process.exit(failed ? 1 : 0)
