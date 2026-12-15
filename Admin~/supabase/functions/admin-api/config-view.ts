// 서비스 연결 값 중 콘솔에 보여도 되는 것. 여기 없는 키는 가린다 — 새 키를 더하고 빠뜨리면 안 보이는 쪽으로 틀린다.
// 비밀값(공유 암호·Private key·클라이언트 보안 비밀번호·액세스 토큰)은 넣지 않는다.
// 콘솔의 가짜 데이터도 이 파일을 쓴다 — Deno 전용 코드를 넣지 않는다.

/** full = 값 그대로, email = 서비스 계정 이메일만 */
export type ConfigShows = "full" | "email";
export type ConfigView = { shows: ConfigShows | null; value: string | null };

type Rule = { shows: ConfigShows; pick: (v: string) => string | null };

// 저장할 때의 형식 검사는 앱 공유 암호 같은 한 덩어리 글자도 통과시킨다 — 점으로 나뉜 ID 꼴일 때만 보인다.
// 길이 제한은 점이 든 토큰(JWT 등)을 거른다.
const dottedId = (v: string) => v.length <= 155 && v.includes(".");

const whole: Rule = { shows: "full", pick: (v) => v };
const dotted: Rule = { shows: "full", pick: (v) => (v.split(",").every((s) => dottedId(s.trim())) ? v : null) };
const accountEmail: Rule = {
  shows: "email",
  pick: (v) => {
    try {
      const email = JSON.parse(v)?.client_email;
      return typeof email === "string" && /^[a-z0-9.-]+@[a-z0-9.-]+\.gserviceaccount\.com$/i.test(email) ? email : null;
    } catch {
      return null;
    }
  },
};

const SHOWN = new Map<string, Rule>([
  ["APPLE_BUNDLE_ID", dotted],
  ["GOOGLE_PACKAGE_NAME", dotted],
  ["GOOGLE_WEB_CLIENT_ID", whole],
  ["GOOGLE_IOS_CLIENT_ID", whole],
  ["APPLE_SERVICES_ID", dotted],
  ["APPLE_TEAM_ID", whole],
  ["APPLE_KEY_ID", whole],
  ["APPLE_IAP_KEY_ID", whole],
  ["APNS_KEY_ID", whole],
  ["APPLE_IAP_ISSUER_ID", whole],
  ["GOOGLE_SERVICE_ACCOUNT_JSON", accountEmail],
  ["FCM_SERVICE_ACCOUNT_JSON", accountEmail],
]);

/** 콘솔에 보낼 값. 형식 검사를 통과하지 못한 값은 다른 칸의 비밀값을 잘못 넣은 것일 수 있어 보내지 않는다. */
export function configView(key: string, value: string, valid: boolean): ConfigView {
  const rule = SHOWN.get(key);
  if (!rule) return { shows: null, value: null };
  return { shows: rule.shows, value: valid && value !== "" ? rule.pick(value) : null };
}
