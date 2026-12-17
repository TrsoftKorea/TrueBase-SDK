// 유니티 「맥에서 빌드」가 쓰는 맥 연결 값. 맥 한 대를 모든 프로젝트가 함께 쓰므로 트루베이스 저장소(hub)에 한 벌만 둔다.
// 저장소(hub/lib/macBuild.ts)와 화면이 이 검사를 함께 쓴다. 에디터가 이 값으로 ssh 를 실행하므로 셸이 달리 읽을 글자와
// 「-」로 시작하는 값(ssh 옵션으로 읽힌다)을 받지 않는다. 에디터(Editor/MacBuild)도 같은 검사를 한 번 더 한다.
export type MacBuildValue = { host: string; user: string; command: string }
export type MacBuildField = keyof MacBuildValue

export const DEFAULT_MAC_COMMAND = '~/Project/BuildOut/bin/build.sh'

const RULES: Record<MacBuildField, { re: RegExp; max: number; format: string }> = {
  host: { re: /^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$/, max: 253, format: '주소는 영문·숫자·점·하이픈만 쓸 수 있고 영문이나 숫자로 시작하고 끝나야 합니다.' },
  user: { re: /^[A-Za-z0-9_][A-Za-z0-9._-]*$/, max: 64, format: '계정은 영문·숫자·밑줄·점·하이픈만 쓸 수 있고 점이나 하이픈으로 시작할 수 없습니다.' },
  command: { re: /^(~\/|\/)[A-Za-z0-9._/~ -]+$/, max: 300, format: '빌드 명령은 ~/ 또는 /로 시작하고 영문·숫자·점·밑줄·빗금·물결표·하이픈·공백만 쓸 수 있습니다.' },
}

/** 값의 잘못된 점. 맞으면 null. */
export function macBuildProblem(field: MacBuildField, value: string): string | null {
  const r = RULES[field]
  if (value.length > r.max) return `${r.max}자까지 넣을 수 있습니다.`
  return r.re.test(value) ? null : r.format
}
