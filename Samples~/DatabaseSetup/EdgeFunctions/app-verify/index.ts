// app-verify
// 정품 앱 확인 — 게임이 스토어에 올린 그대로인지, 고쳐서 다시 만든 앱인지 본다.
// 안드로이드는 Play Integrity, 아이폰은 App Attest. 결과는 app_checks 에 남고, 고친 앱이면 운영 콘솔 「조작 의심」에 뜬다.
// 무엇이 나와도 로그인·저장을 막지 않고, 게임에도 판정을 돌려주지 않는다(조작하는 쪽에 힌트가 된다).
//
// 필요한 값(운영 콘솔 "설정"):
//   안드로이드  GOOGLE_PACKAGE_NAME, GOOGLE_WEB_CLIENT_ID(앞 숫자가 Cloud 프로젝트 번호),
//              GOOGLE_SERVICE_ACCOUNT_JSON 또는 FCM_SERVICE_ACCOUNT_JSON(그 Cloud 프로젝트의 것)
//              + Play Console 에서 그 Cloud 프로젝트를 Play Integrity API 에 연결
//   아이폰      APPLE_TEAM_ID, APPLE_BUNDLE_ID
// 값이 없으면 'unknown' 으로만 남긴다.
//
// 요청 Body (JSON, 사용자 JWT 필수):
//   { "action": "start" }                                             → { ok, challenge, google_project_number }. challenge 가 null 이면 확인을 꺼 둔 것
//   { "action": "android", "token" 또는 "error", "app_version" }       token 은 requestHash 를 challenge 로 준 것
//   { "action": "ios", "key_id", "attestation" 또는 "error", "app_version" }  attestation 은 clientDataHash 를 SHA256(challenge) 로 준 것

import { Buffer } from "node:buffer";
import { createPublicKey, verify as verifySignature } from "node:crypto";
import { createClient } from "npm:@supabase/supabase-js@2";

// ═══ BEGIN server-config ═══ (Tools~/SdkAudit R16 이 엣지 함수마다 이 구간이 글자 그대로 같은지 대조한다)
// 스토어·애플 연동 값. 운영 콘솔 "설정"에서 넣은 값(DB Vault)을 먼저 쓰고, 없으면 Edge Function Secrets 를 쓴다.
// 1분 동안 기억해 둔다 — 콘솔에서 바꾼 값은 늦어도 1분 뒤부터 걸린다. 읽기에 실패하면 이미 기억해 둔 값을 계속 쓰고,
// 기억해 둔 값이 없을 때만(함수가 막 깨어났을 때) Secrets 로 넘어간다.
let serverConfigCache: { at: number; values: Record<string, string> } | null = null;

async function serverConfig(key: string): Promise<string> {
  if (!serverConfigCache || Date.now() - serverConfigCache.at > 60_000) {
    const db = createClient(Deno.env.get("SUPABASE_URL")!, JSON.parse(Deno.env.get("SUPABASE_SECRET_KEYS")!).default, {
      auth: { autoRefreshToken: false, persistSession: false },
    });
    const { data, error } = await db.rpc("ts_server_config_get");
    if (error) console.warn(`[server-config] 콘솔 설정값을 읽지 못해 Secrets 를 씁니다: ${error.message}`);
    else serverConfigCache = { at: Date.now(), values: (data ?? {}) as Record<string, string> };
  }
  const fromConsole = (serverConfigCache?.values[key] ?? "").trim();
  return fromConsole !== "" ? fromConsole : (Deno.env.get(key) ?? "").trim();
}

async function serverConfigList(key: string): Promise<string[]> {
  return (await serverConfig(key)).split(",").map((s) => s.trim()).filter((s) => s.length > 0);
}
// ═══ END server-config ═══

// ═══ BEGIN apple-jws ═══ (Tools~/AppleJwsCheck 가 이 구간만 떼어 내 Node 로 시험한다 — 구간 밖의 것을 참조하지 말 것)
// StoreKit 2 JWS(signedTransactionInfo) 검증.
//
// JWS 헤더의 x5c 는 [리프, 중간, 루트] 인증서 체인이다. 헤더에 딸려 온 인증서로 서명만 확인하면
// 누구든 자기 인증서를 넣어 서명한 가짜 영수증이 통과한다 — 그래서 아래를 모두 확인한다.
//   1) 루트가 애플 루트(Apple Root CA - G3)와 바이트 단위로 같다
//   2) 중간 인증서가 루트로, 리프가 중간 인증서로 서명됐다
//   3) 애플이 정한 표식 확장(OID)이 중간·리프에 있다
//   4) JWS 서명이 리프 키로 맞는다
//   5) 세 인증서가 거래 서명 시각(signedDate)에 유효했다 — 오래된 거래를 다시 검증해도 통과하도록
//      "지금"이 아니라 서명 시각을 기준으로 삼는다(애플 공식 라이브러리와 같은 기준)
//
// 외부 라이브러리 없이 WebCrypto 만 쓴다 — Deno(엣지 함수)와 Node(로컬 시험)에서 같은 코드가 돈다.

// https://www.apple.com/certificateauthority/AppleRootCA-G3.cer
// SHA-256 63:34:3A:BF:B8:9A:6A:03:EB:B5:7E:9B:3F:5F:A7:BE:7C:4F:5C:75:6F:30:17:B3:A8:C4:88:C3:65:3E:91:79
const APPLE_ROOT_CA_G3_B64 =
  "MIICQzCCAcmgAwIBAgIILcX8iNLFS5UwCgYIKoZIzj0EAwMwZzEbMBkGA1UEAwwSQXBwbGUgUm9vdCBDQSAtIEczMSYwJAYDVQQLDB1BcHBsZSBDZXJ0aWZpY2F0aW9uIEF1dGhvcml0eTETMBEGA1UECgwKQXBwbGUgSW5jLjELMAkGA1UEBhMCVVMwHhcNMTQwNDMwMTgxOTA2WhcNMzkwNDMwMTgxOTA2WjBnMRswGQYDVQQDDBJBcHBsZSBSb290IENBIC0gRzMxJjAkBgNVBAsMHUFwcGxlIENlcnRpZmljYXRpb24gQXV0aG9yaXR5MRMwEQYDVQQKDApBcHBsZSBJbmMuMQswCQYDVQQGEwJVUzB2MBAGByqGSM49AgEGBSuBBAAiA2IABJjpLz1AcqTtkyJygRMc3RCV8cWjTnHcFBbZDuWmBSp3ZHtfTjjTuxxEtX/1H7YyYl3J6YRbTzBPEVoA/VhYDKX1DyxNB0cTddqXl5dvMVztK517IDvYuVTZXpmkOlEKMaNCMEAwHQYDVR0OBBYEFLuw3qFYM4iapIqZ3r6966/ayySrMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoGCCqGSM49BAMDA2gAMGUCMQCD6cHEFl4aXTQY2e3v9GwOAEZLuN+yRhHFD/3meoyhpmvOwgPUnPWTxnS4at+qIxUCMG1mihDK1A3UT82NQz60imOlM27jbdoXt2QfyFMm+YhidDkLF1vLUagM6BgD56KyKA==";

// 애플이 App Store 서명 인증서에 넣는 표식. 없으면 애플 루트 아래의 다른 용도 인증서다.
const OID_APPLE_RECEIPT_SIGNING_LEAF = "1.2.840.113635.100.6.11.1";
const OID_APPLE_WWDR_INTERMEDIATE    = "1.2.840.113635.100.6.2.1";

const OID_ECDSA_SHA256 = "1.2.840.10045.4.3.2";
const OID_ECDSA_SHA384 = "1.2.840.10045.4.3.3";
const OID_CURVE_P256   = "1.2.840.10045.3.1.7";
const OID_CURVE_P384   = "1.3.132.0.34";

export class AppleJwsError extends Error {}

type Tlv = { tag: number; start: number; end: number; headerStart: number };

// 입력은 공격자가 보낸 바이트다. 모든 길이를 부모 경계(limit) 안으로 가두고, 각 원소가 반드시 앞으로
// 나아가게 한다 — 그러지 않으면 음수·0 길이로 children 이 제자리를 돌며 메모리를 다 먹는다.
function readTlv(b: Uint8Array, pos: number, limit: number = b.length): Tlv {
  const headerStart = pos;
  if (pos + 2 > limit) throw new AppleJwsError("der_truncated");
  const tag = b[pos++];
  let len = b[pos++];
  if (len & 0x80) {
    const n = len & 0x7f;
    if (n === 0 || n > 3) throw new AppleJwsError("der_bad_length");   // 인증서는 16MB 를 넘지 않는다
    if (pos + n > limit) throw new AppleJwsError("der_truncated");
    len = 0;
    for (let i = 0; i < n; i++) len = len * 256 + b[pos++];
  }
  const end = pos + len;
  if (end > limit) throw new AppleJwsError("der_truncated");
  return { tag, start: pos, end, headerStart };
}

function children(b: Uint8Array, parent: Tlv): Tlv[] {
  const out: Tlv[] = [];
  for (let p = parent.start; p < parent.end;) {
    const t = readTlv(b, p, parent.end);
    out.push(t);
    p = t.end;   // 헤더가 최소 2바이트라 t.end > p 가 보장된다
  }
  return out;
}

function oidToString(b: Uint8Array, t: Tlv): string {
  if (t.tag !== 0x06) throw new AppleJwsError("der_expected_oid");
  const v = b.subarray(t.start, t.end);
  const parts = [Math.floor(v[0] / 40), v[0] % 40];
  let acc = 0;
  for (let i = 1; i < v.length; i++) {
    acc = acc * 128 + (v[i] & 0x7f);
    if ((v[i] & 0x80) === 0) { parts.push(acc); acc = 0; }
  }
  return parts.join(".");
}

function parseTime(b: Uint8Array, t: Tlv): number {
  const s = new TextDecoder().decode(b.subarray(t.start, t.end));
  let y: number, rest: string;
  if (t.tag === 0x17) {           // UTCTime YYMMDDHHMMSSZ
    const yy = Number(s.slice(0, 2));
    y = yy >= 50 ? 1900 + yy : 2000 + yy;
    rest = s.slice(2);
  } else if (t.tag === 0x18) {    // GeneralizedTime YYYYMMDDHHMMSSZ
    y = Number(s.slice(0, 4));
    rest = s.slice(4);
  } else {
    throw new AppleJwsError("der_bad_time");
  }
  return Date.UTC(y, Number(rest.slice(0, 2)) - 1, Number(rest.slice(2, 4)),
    Number(rest.slice(4, 6)), Number(rest.slice(6, 8)), Number(rest.slice(8, 10)));
}

type ParsedCert = {
  der: Uint8Array;
  tbs: Uint8Array;
  sigAlg: string;
  sigDer: Uint8Array;
  notBefore: number;
  notAfter: number;
  spki: Uint8Array;
  curve: string;
  extensionOids: Set<string>;
};

function parseCert(der: Uint8Array): ParsedCert {
  const cert = readTlv(der, 0);
  const [tbsT, sigAlgT, sigT] = children(der, cert);
  if (!tbsT || !sigAlgT || !sigT || sigT.tag !== 0x03) throw new AppleJwsError("cert_malformed");

  const sigAlg = oidToString(der, children(der, sigAlgT)[0]);
  const sigDer = der.subarray(sigT.start + 1, sigT.end);   // BIT STRING 첫 바이트(남는 비트 수) 제외

  let tbsItems = children(der, tbsT);
  if (tbsItems[0].tag === 0xa0) tbsItems = tbsItems.slice(1);   // [0] version
  // serial, signature, issuer, validity, subject, spki, [extensions...]
  const validity = children(der, tbsItems[3]);
  const spkiT = tbsItems[5];
  const spkiAlg = children(der, children(der, spkiT)[0]);
  const curve = spkiAlg[1] ? oidToString(der, spkiAlg[1]) : "";

  const extensionOids = new Set<string>();
  const extWrap = tbsItems.find((t) => t.tag === 0xa3);
  if (extWrap) {
    for (const ext of children(der, children(der, extWrap)[0])) {
      extensionOids.add(oidToString(der, children(der, ext)[0]));
    }
  }

  return {
    der,
    tbs: der.subarray(tbsT.headerStart, tbsT.end),
    sigAlg,
    sigDer,
    notBefore: parseTime(der, validity[0]),
    notAfter: parseTime(der, validity[1]),
    spki: der.subarray(spkiT.headerStart, spkiT.end),
    curve,
    extensionOids,
  };
}

// DER ECDSA-Sig-Value(SEQUENCE{r,s}) → WebCrypto 가 받는 고정 길이 r||s
function ecdsaDerToRaw(sig: Uint8Array, size: number): Uint8Array {
  const seq = readTlv(sig, 0);
  const [r, s] = children(sig, seq);
  const out = new Uint8Array(size * 2);
  const put = (t: Tlv, offset: number) => {
    let v = sig.subarray(t.start, t.end);
    while (v.length > size && v[0] === 0) v = v.subarray(1);
    if (v.length > size) throw new AppleJwsError("ecdsa_bad_integer");
    out.set(v, offset + size - v.length);
  };
  put(r, 0);
  put(s, size);
  return out;
}

async function importEcKey(cert: ParsedCert): Promise<{ key: CryptoKey; size: number }> {
  const namedCurve = cert.curve === OID_CURVE_P256 ? "P-256"
    : cert.curve === OID_CURVE_P384 ? "P-384" : null;
  if (!namedCurve) throw new AppleJwsError("cert_unsupported_curve");
  const key = await crypto.subtle.importKey("spki", cert.spki, { name: "ECDSA", namedCurve }, false, ["verify"]);
  return { key, size: namedCurve === "P-256" ? 32 : 48 };
}

async function assertSignedBy(child: ParsedCert, issuer: ParsedCert, failCode: string): Promise<void> {
  const hash = child.sigAlg === OID_ECDSA_SHA256 ? "SHA-256"
    : child.sigAlg === OID_ECDSA_SHA384 ? "SHA-384" : null;
  if (!hash) throw new AppleJwsError("cert_unsupported_signature");
  const { key, size } = await importEcKey(issuer);
  const ok = await crypto.subtle.verify({ name: "ECDSA", hash }, key, ecdsaDerToRaw(child.sigDer, size), child.tbs);
  if (!ok) throw new AppleJwsError(failCode);
}

function b64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

function b64UrlToBytes(s: string): Uint8Array {
  const b64 = s.replace(/-/g, "+").replace(/_/g, "/");
  return b64ToBytes(b64 + "=".repeat((4 - (b64.length % 4)) % 4));
}

function sameBytes(a: Uint8Array, b: Uint8Array): boolean {
  if (a.length !== b.length) return false;
  for (let i = 0; i < a.length; i++) if (a[i] !== b[i]) return false;
  return true;
}

export type AppleJwsOptions = {
  // 시험용으로만 바꾼다. 운영에서는 기본값(애플 루트)을 쓴다.
  rootCertificateB64?: string;
};

/**
 * StoreKit 2 JWS 를 검증하고 페이로드를 돌려준다. 하나라도 어긋나면 AppleJwsError 를 던진다.
 * 번들 ID·환경 대조는 호출부 몫이다(서버 설정을 아는 쪽이 판단한다).
 */
export async function verifyAppleJws<T extends { signedDate?: number }>(
  jws: string,
  options: AppleJwsOptions = {},
): Promise<T> {
  const parts = jws.split(".");
  if (parts.length !== 3) throw new AppleJwsError("jws_malformed");
  const [h, p, s] = parts;

  let header: { alg?: string; x5c?: string[] };
  try {
    header = JSON.parse(new TextDecoder().decode(b64UrlToBytes(h)));
  } catch {
    throw new AppleJwsError("jws_bad_header");
  }
  if (header.alg !== "ES256") throw new AppleJwsError("jws_unexpected_alg");
  if (!Array.isArray(header.x5c) || header.x5c.length !== 3) throw new AppleJwsError("jws_bad_x5c");

  const [leaf, intermediate, root] = header.x5c.map((c) => parseCert(b64ToBytes(c)));

  const pinnedRoot = b64ToBytes(options.rootCertificateB64 ?? APPLE_ROOT_CA_G3_B64);
  if (!sameBytes(root.der, pinnedRoot)) throw new AppleJwsError("cert_root_not_apple");

  if (!intermediate.extensionOids.has(OID_APPLE_WWDR_INTERMEDIATE)) throw new AppleJwsError("cert_intermediate_not_apple");
  if (!leaf.extensionOids.has(OID_APPLE_RECEIPT_SIGNING_LEAF)) throw new AppleJwsError("cert_leaf_not_apple");

  await assertSignedBy(intermediate, root, "cert_intermediate_signature_invalid");
  await assertSignedBy(leaf, intermediate, "cert_leaf_signature_invalid");

  // JWS 서명은 이미 r||s(64바이트) 형식이다.
  const { key } = await importEcKey(leaf);
  const signed = new TextEncoder().encode(`${h}.${p}`);
  const ok = await crypto.subtle.verify({ name: "ECDSA", hash: "SHA-256" }, key, b64UrlToBytes(s), signed);
  if (!ok) throw new AppleJwsError("jws_signature_invalid");

  const payload = JSON.parse(new TextDecoder().decode(b64UrlToBytes(p))) as T;

  const at = typeof payload.signedDate === "number" ? payload.signedDate : Date.now();
  for (const c of [leaf, intermediate, root]) {
    if (at < c.notBefore || at > c.notAfter) throw new AppleJwsError("cert_not_valid_at_signed_date");
  }

  return payload;
}
// ═══ END apple-jws ═══

// ═══ BEGIN app-attest ═══ (Tools~/AppAttestCheck 가 이 구간을 apple-jws 구간과 함께 떼어 내 Node 로 시험한다)
// App Attest 증명서 확인. 애플 문서 "Validating apps that connect to your server" 의 순서 그대로다.
// 인증서 읽기는 위 apple-jws 구간의 것을 쓴다. 서명 확인은 따로 한다 — 리프가 P-384 키로 SHA-256 서명돼 있는데
// Deno 의 WebCrypto 는 그 짝을 지원하지 않는다.

// https://www.apple.com/certificateauthority/Apple_App_Attestation_Root_CA.pem
const APP_ATTEST_ROOT_CA_B64 =
  "MIICITCCAaegAwIBAgIQC/O+DvHN0uD7jG5yH2IXmDAKBggqhkjOPQQDAzBSMSYwJAYDVQQDDB1BcHBsZSBBcHAgQXR0ZXN0YXRpb24gUm9vdCBDQTETMBEGA1UECgwKQXBwbGUgSW5jLjETMBEGA1UECAwKQ2FsaWZvcm5pYTAeFw0yMDAzMTgxODMyNTNaFw00NTAzMTUwMDAwMDBaMFIxJjAkBgNVBAMMHUFwcGxlIEFwcCBBdHRlc3RhdGlvbiBSb290IENBMRMwEQYDVQQKDApBcHBsZSBJbmMuMRMwEQYDVQQIDApDYWxpZm9ybmlhMHYwEAYHKoZIzj0CAQYFK4EEACIDYgAERTHhmLW07ATaFQIEVwTtT4dyctdhNbJhFs/Ii2FdCgAHGbpphY3+d8qjuDngIN3WVhQUBHAoMeQ/cLiP1sOUtgjqK9auYen1mMEvRq9Sk3Jm5X8U62H+xTD3FE9TgS41o0IwQDAPBgNVHRMBAf8EBTADAQH/MB0GA1UdDgQWBBSskRBTM72+aEH/pwyp5frq5eWKoTAOBgNVHQ8BAf8EBAMCAQYwCgYIKoZIzj0EAwMDaAAwZQIwQgFGnByvsiVbpTKwSga0kP0e8EeDS4+sQmTvb7vn53O5+FRXgeLhpJ06ysC5PrOyAjEAp5U4xDgEgllF7En3VcE3iexZZtKeYnpqtijVoyFraWVIyd/dganmrduC1bmTBGwD";
const OID_APP_ATTEST_NONCE = "1.2.840.113635.100.8.2";

// 이 앱이 만든 증명서가 아니다 — 고친 앱이거나 꾸며 낸 값. 그 밖의 오류(모양이 깨짐 등)와 가른다.
export class NotGenuineError extends Error {}

type Cbor = number | string | Uint8Array | Cbor[] | Map<Cbor, Cbor> | boolean | null;

// 증명서에 나오는 종류만 읽는다(정수·바이트열·글자·배열·맵). 길이는 모두 남은 바이트 안으로 가둔다.
function readCbor(b: Uint8Array, pos = 0, depth = 0): { value: Cbor; end: number } {
  if (depth > 8 || pos >= b.length) throw new Error("cbor_malformed");
  const major = b[pos] >> 5;
  const info = b[pos++] & 0x1f;
  let len = info;
  if (info >= 24 && info <= 26) {
    const n = 1 << (info - 24);
    if (pos + n > b.length) throw new Error("cbor_truncated");
    len = 0;
    for (let i = 0; i < n; i++) len = len * 256 + b[pos++];
  } else if (info > 26) {
    throw new Error("cbor_unsupported");
  }
  if (major === 0) return { value: len, end: pos };
  if (major === 1) return { value: -1 - len, end: pos };
  if (major === 2 || major === 3) {
    if (pos + len > b.length) throw new Error("cbor_truncated");
    const raw = b.subarray(pos, pos + len);
    return { value: major === 2 ? raw : new TextDecoder().decode(raw), end: pos + len };
  }
  if (major === 4) {
    const out: Cbor[] = [];
    for (let i = 0; i < len; i++) {
      const r = readCbor(b, pos, depth + 1);
      out.push(r.value);
      pos = r.end;
    }
    return { value: out, end: pos };
  }
  if (major === 5) {
    const out = new Map<Cbor, Cbor>();
    for (let i = 0; i < len; i++) {
      const k = readCbor(b, pos, depth + 1);
      const v = readCbor(b, k.end, depth + 1);
      out.set(k.value, v.value);
      pos = v.end;
    }
    return { value: out, end: pos };
  }
  throw new Error("cbor_unsupported");
}

const sha256 = async (data: Uint8Array): Promise<Uint8Array> =>
  new Uint8Array(await crypto.subtle.digest("SHA-256", data as BufferSource));

function concatBytes(a: Uint8Array, b: Uint8Array): Uint8Array {
  const out = new Uint8Array(a.length + b.length);
  out.set(a);
  out.set(b, a.length);
  return out;
}

function signedBy(child: ParsedCert, issuer: ParsedCert): boolean {
  const hash = child.sigAlg === OID_ECDSA_SHA256 ? "sha256" : child.sigAlg === OID_ECDSA_SHA384 ? "sha384" : null;
  if (!hash) throw new Error("cert_unsupported_signature");
  const key = createPublicKey({ key: Buffer.from(issuer.spki), format: "der", type: "spki" });
  return verifySignature(hash, child.tbs, key, child.sigDer);
}

// 리프 인증서의 애플 확장 값: OCTET STRING { SEQUENCE { [1] { OCTET STRING 32바이트 } } }
function readNonceExtension(der: Uint8Array): Uint8Array | null {
  const tbs = children(der, readTlv(der, 0))[0];
  const wrap = children(der, tbs).find((t) => t.tag === 0xa3);
  if (!wrap) return null;
  for (const ext of children(der, children(der, wrap)[0])) {
    const items = children(der, ext);
    if (oidToString(der, items[0]) !== OID_APP_ATTEST_NONCE) continue;
    const octet = items[items.length - 1];
    if (octet.tag !== 0x04) return null;
    const tagged = children(der, readTlv(der, octet.start, octet.end)).find((t) => t.tag === 0xa1);
    if (!tagged) return null;
    const inner = readTlv(der, tagged.start, tagged.end);
    return inner.tag === 0x04 ? der.subarray(inner.start, inner.end) : null;
  }
  return null;
}

export type AttestInput = { attestationB64: string; keyIdB64: string; challenge: string; appIds: string[] };

/** 맞으면 환경을 돌려주고, 이 앱의 것이 아니면 NotGenuineError, 읽을 수 없으면 그 밖의 오류를 던진다. */
export async function verifyAppAttest(
  input: AttestInput,
  options: { rootCertificateB64?: string; at?: number } = {},
): Promise<{ environment: "production" | "sandbox"; appId: string }> {
  const top = readCbor(b64ToBytes(input.attestationB64)).value;
  if (!(top instanceof Map) || top.get("fmt") !== "apple-appattest") throw new Error("attest_bad_format");
  const stmt = top.get("attStmt");
  const authData = top.get("authData");
  if (!(stmt instanceof Map) || !(authData instanceof Uint8Array) || authData.length < 55) throw new Error("attest_bad_format");
  const x5c = stmt.get("x5c");
  if (!Array.isArray(x5c) || x5c.length !== 2 || !x5c.every((c) => c instanceof Uint8Array)) throw new Error("attest_bad_x5c");

  // 1. 인증서 체인이 애플 App Attest 루트로 이어지는가
  const [leaf, intermediate] = (x5c as Uint8Array[]).map((c) => parseCert(c));
  const root = parseCert(b64ToBytes(options.rootCertificateB64 ?? APP_ATTEST_ROOT_CA_B64));
  if (!signedBy(leaf, intermediate)) throw new NotGenuineError("leaf_signature_invalid");
  if (!signedBy(intermediate, root)) throw new NotGenuineError("chain_not_apple");
  const at = options.at ?? Date.now();
  if ([leaf, intermediate].some((c) => at < c.notBefore - 300_000 || at > c.notAfter)) throw new NotGenuineError("cert_expired");

  // 2~4. 우리가 준 글자로 만든 증명서인가
  const nonce = await sha256(concatBytes(authData, await sha256(new TextEncoder().encode(input.challenge))));
  const certNonce = readNonceExtension(leaf.der);
  if (!certNonce || !sameBytes(certNonce, nonce)) throw new NotGenuineError("nonce_mismatch");

  // 5. 키 번호가 그 인증서의 공개 키에서 나온 것인가(공개 키는 SPKI 맨 끝 65바이트 — 압축 안 한 P-256 점)
  const keyId = b64ToBytes(input.keyIdB64);
  if (!sameBytes(await sha256(leaf.spki.subarray(leaf.spki.length - 65)), keyId)) throw new NotGenuineError("key_mismatch");

  // 6. 우리 팀이 서명한 우리 앱인가. 다른 사람이 다시 서명한 앱은 여기서 걸린다.
  const rpIdHash = authData.subarray(0, 32);
  let appId = "";
  for (const id of input.appIds) if (sameBytes(await sha256(new TextEncoder().encode(id)), rpIdHash)) appId = id;
  if (!appId) throw new NotGenuineError("app_id_mismatch");

  // 7~9. 새 키인가(횟수 0), 환경, 키 번호
  if (authData.subarray(33, 37).some((x) => x !== 0)) throw new NotGenuineError("counter_not_zero");
  const aaguid = new TextDecoder().decode(authData.subarray(37, 53)).replace(/\0+$/, "");
  if (aaguid !== "appattest" && !aaguid.startsWith("appattest")) throw new NotGenuineError("aaguid_unknown");
  const idLength = authData[53] * 256 + authData[54];
  if (!sameBytes(authData.subarray(55, 55 + idLength), keyId)) throw new NotGenuineError("credential_mismatch");
  return { environment: aaguid === "appattest" ? "production" : "sandbox", appId };
}
// ═══ END app-attest ═══

// 판정 조회에 쓸 액세스 토큰. purchase-verify-google 의 것과 권한 범위만 다르다.
async function integrityAccessToken(serviceAccountJson: string): Promise<string> {
  const sa = JSON.parse(serviceAccountJson) as { client_email: string; private_key: string };
  const now = Math.floor(Date.now() / 1000);
  const part = (v: unknown) => b64url(new TextEncoder().encode(JSON.stringify(v)));
  const input = `${part({ alg: "RS256", typ: "JWT" })}.${part({
    iss: sa.client_email, scope: "https://www.googleapis.com/auth/playintegrity", aud: "https://oauth2.googleapis.com/token", iat: now, exp: now + 600,
  })}`;
  const key = await crypto.subtle.importKey(
    "pkcs8", b64ToBytes(sa.private_key.replace(/-----[^-]+-----/g, "").replace(/\\n/g, "").replace(/\s+/g, "")) as BufferSource,
    { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" }, false, ["sign"]);
  const sig = new Uint8Array(await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, new TextEncoder().encode(input)));
  const res = await fetch("https://oauth2.googleapis.com/token", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "urn:ietf:params:oauth:grant-type:jwt-bearer", assertion: `${input}.${b64url(sig)}` }),
    signal: AbortSignal.timeout(8000),
  });
  const token = (await res.json() as { access_token?: string }).access_token;
  if (!token) throw new Error(`google_token_${res.status}`);
  return token;
}

const b64url = (bytes: Uint8Array) =>
  btoa(String.fromCharCode(...bytes)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");

type IntegrityPayload = {
  requestDetails?: { requestPackageName?: string; requestHash?: string };
  appIntegrity?: { appRecognitionVerdict?: string; packageName?: string; certificateSha256Digest?: string[]; versionCode?: string };
  accountDetails?: { appLicensingVerdict?: string };
  deviceIntegrity?: { deviceRecognitionVerdict?: string[] };
};

type Verdict = { verdict: "ok" | "modified" | "unknown"; detail: Record<string, unknown> };
const unknown = (reason: string): Verdict => ({ verdict: "unknown", detail: { reason } });

async function checkAndroid(token: string, challenge: string): Promise<Verdict> {
  // 패키지 이름이 여럿이면(쉼표) 토큰을 낸 앱의 이름에서만 풀린다 — 하나씩 시도한다.
  const packageNames = await serverConfigList("GOOGLE_PACKAGE_NAME");
  if (packageNames.length === 0) return unknown("package_name_not_set");

  // 결제 확인용과 푸시용 서비스 계정 가운데 Play Console 에 연결한 Cloud 프로젝트의 것이 답한다.
  let reason = "service_account_not_set";
  const tried: Record<string, string> = {};
  let payload: IntegrityPayload | null = null;
  let packageName = "";
  decode:
  for (const candidate of packageNames)
  for (const name of ["GOOGLE_SERVICE_ACCOUNT_JSON", "FCM_SERVICE_ACCOUNT_JSON"]) {
    const account = await serverConfig(name);
    if (!account) continue;
    const label = packageNames.length > 1 ? `${name} ${candidate}` : name;
    try {
      const res = await fetch(`https://playintegrity.googleapis.com/v1/${encodeURIComponent(candidate)}:decodeIntegrityToken`, {
        method: "POST",
        headers: { Authorization: `Bearer ${await integrityAccessToken(account)}`, "Content-Type": "application/json" },
        body: JSON.stringify({ integrity_token: token }),
        signal: AbortSignal.timeout(8000),
      });
      if (res.ok) {
        payload = (await res.json() as { tokenPayloadExternal?: IntegrityPayload }).tokenPayloadExternal ?? null;
        packageName = candidate;
        break decode;
      }
      const body = await res.text();
      reason = `google_${res.status}`;
      tried[label] = `${res.status} ${body.match(/"reason":\s*"([A-Z_]+)"/)?.[1] ?? body.match(/"status":\s*"([A-Z_]+)"/)?.[1] ?? ""}`.trim();
      console.warn(`[app-verify] Play Integrity 조회 실패(${label}): ${res.status} ${body.slice(0, 300)}`);
    } catch (e) {
      reason = "google_unreachable";
      tried[label] = "unreachable";
      console.warn(`[app-verify] Play Integrity 조회 오류(${label}): ${e instanceof Error ? e.message : String(e)}`);
    }
  }
  if (!payload) return { verdict: "unknown", detail: { reason, tried } };

  const app = payload.appIntegrity ?? {};
  const detail = {
    app: app.appRecognitionVerdict ?? "UNEVALUATED",
    license: payload.accountDetails?.appLicensingVerdict ?? "UNEVALUATED",
    device: payload.deviceIntegrity?.deviceRecognitionVerdict ?? [],
    package: app.packageName ?? null,
    version_code: app.versionCode ?? null,
    signer: app.certificateSha256Digest?.[0] ?? null,
  };
  // 남이 받은 토큰을 가져다 내도 우리가 준 글자가 들어 있지 않아 걸린다.
  if (payload.requestDetails?.requestHash !== challenge) return { verdict: "modified", detail: { ...detail, reason: "request_mismatch" } };
  if (payload.requestDetails?.requestPackageName !== packageName) return { verdict: "modified", detail: { ...detail, reason: "package_mismatch" } };
  if (detail.app === "PLAY_RECOGNIZED") return { verdict: "ok", detail };
  if (detail.app === "UNRECOGNIZED_VERSION") return { verdict: "modified", detail: { ...detail, reason: "not_from_store" } };
  return { verdict: "unknown", detail: { ...detail, reason: "not_evaluated" } };
}

async function checkIos(attestation: string, keyId: string, challenge: string): Promise<Verdict> {
  const teamId = await serverConfig("APPLE_TEAM_ID");
  const bundles = await serverConfigList("APPLE_BUNDLE_ID");
  if (!teamId || bundles.length === 0) return unknown("apple_config_not_set");
  try {
    const r = await verifyAppAttest({ attestationB64: attestation, keyIdB64: keyId, challenge, appIds: bundles.map((b) => `${teamId}.${b}`) });
    return { verdict: "ok", detail: { environment: r.environment } };
  } catch (e) {
    const reason = e instanceof Error ? e.message : String(e);
    return { verdict: e instanceof NotGenuineError ? "modified" : "unknown", detail: { reason } };
  }
}

// ═══ BEGIN request-limit ═══ (Tools~/SdkAudit R16 이 엣지 함수마다 이 구간이 글자 그대로 같은지 대조한다)
// 콘솔 "설정 › 요청 제한" — 이 함수 호출도 게임의 데이터 요청과 같은 기준으로 센다. 빈 DB 함수(ts_request_limit_ping)를
// 사용자 로그인으로 불러 DB 의 사전 검사(ts_request_limit_check)를 태운다. 제한 중이면 그쪽이 429 로 거절한다.
// 검사 자체가 실패하거나 2초 안에 답이 없으면 막지 않는다 — 제한 기능이 고장 나도 게임이 멈추지 않게.
async function requestLimited(authHeader: string): Promise<boolean> {
  try {
    const res = await fetch(`${Deno.env.get("SUPABASE_URL")}/rest/v1/rpc/ts_request_limit_ping`, {
      method: "POST",
      headers: {
        Authorization: authHeader,
        apikey: JSON.parse(Deno.env.get("SUPABASE_PUBLISHABLE_KEYS")!).default,
        "Content-Type": "application/json",
      },
      body: "{}",
      signal: AbortSignal.timeout(2000),
    });
    await res.body?.cancel();
    return res.status === 429;
  } catch {
    return false;
  }
}
// ═══ END request-limit ═══

// ═══ BEGIN usage-count ═══ (Tools~/SdkAudit 가 엣지 함수마다 이 구간이 글자 그대로 같은지 대조한다)
// 운영 콘솔 "서버 상태"의 서버 함수 호출 수에 1 을 더한다. 응답을 기다리지 않고, 실패해도 이 함수의 동작에는 영향이 없다.
// 미리 거치는 OPTIONS 요청은 Supabase 요금도 세지 않아 빼고 센다.
function countCall(name: string, req: Request): void {
  if (req.method === "OPTIONS") return;
  try {
    const key = JSON.parse(Deno.env.get("SUPABASE_SECRET_KEYS") ?? "{}").default ?? "";
    const done = fetch(`${Deno.env.get("SUPABASE_URL")}/rest/v1/rpc/ts_usage_count_call`, {
      method: "POST",
      headers: { apikey: key, Authorization: `Bearer ${key}`, "Content-Type": "application/json" },
      body: JSON.stringify({ p_name: name }),
    }).then((r) => r.body?.cancel()).catch(() => {});
    // 응답을 돌려준 뒤에도 이 요청이 끝날 때까지 함수가 살아 있게 한다.
    (globalThis as { EdgeRuntime?: { waitUntil(p: Promise<unknown>): void } }).EdgeRuntime?.waitUntil(done);
  } catch {
    // 세기 실패는 무시한다.
  }
}
// ═══ END usage-count ═══

type VerifyRequest = {
  action?: string;
  token?: string;
  key_id?: string;
  attestation?: string;
  error?: string;
  app_version?: string;
};

const SUPABASE_URL = Deno.env.get("SUPABASE_URL")!;
const SUPABASE_PUBLISHABLE_KEY = JSON.parse(Deno.env.get("SUPABASE_PUBLISHABLE_KEYS")!).default;
const SUPABASE_SECRET_KEY = JSON.parse(Deno.env.get("SUPABASE_SECRET_KEYS")!).default;

const json = (body: Record<string, unknown>, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

const text = (v: unknown, max: number) => (typeof v === "string" ? v.slice(0, max) : "");

Deno.serve(async (req) => {
  countCall("app-verify", req);
  try {
    return await handle(req);
  } catch (e) {
    console.error(`[app-verify] 처리 중 예외: ${e}`);
    return json({ ok: false, reason: "app_verify_failed" }, 500);
  }
});

async function handle(req: Request): Promise<Response> {
  const authHeader = req.headers.get("Authorization") ?? "";
  if (!authHeader.startsWith("Bearer ")) return json({ ok: false, reason: "missing_jwt" }, 401);
  if (await requestLimited(authHeader)) return json({ ok: false, reason: "request_limited" }, 429);

  const userClient = createClient(SUPABASE_URL, SUPABASE_PUBLISHABLE_KEY, { global: { headers: { Authorization: authHeader } } });
  const { data: { user }, error: authError } = await userClient.auth.getUser();
  if (authError || !user) return json({ ok: false, reason: "user_not_found" }, 401);

  let body: VerifyRequest;
  try {
    body = await req.json();
  } catch {
    return json({ ok: false, reason: "invalid_json" }, 400);
  }
  const db = createClient(SUPABASE_URL, SUPABASE_SECRET_KEY, { auth: { autoRefreshToken: false, persistSession: false } });

  if (body.action === "start") {
    const { data, error } = await db.rpc("ts_app_check_start", { p_account: user.id });
    if (error) throw new Error(error.message);
    const number = (await serverConfig("GOOGLE_WEB_CLIENT_ID")).match(/^(\d{6,})-/)?.[1] ?? null;
    return json({ ok: true, challenge: data ?? null, google_project_number: number });
  }

  if (body.action !== "android" && body.action !== "ios") return json({ ok: false, reason: "unknown_action" }, 400);

  const { data: challenge, error: takeError } = await db.rpc("ts_app_check_take", { p_account: user.id });
  if (takeError) throw new Error(takeError.message);
  if (!challenge) return json({ ok: false, reason: "challenge_expired" }, 400);

  const error = text(body.error, 80);
  let result: Verdict;
  if (error) {
    result = { verdict: "unknown", detail: { reason: "client_error", error } };
  } else if (body.action === "android") {
    const token = text(body.token, 20_000);
    if (!token) return json({ ok: false, reason: "missing_token" }, 400);
    result = await checkAndroid(token, challenge);
  } else {
    const attestation = text(body.attestation, 20_000);
    const keyId = text(body.key_id, 200);
    if (!attestation || !keyId) return json({ ok: false, reason: "missing_attestation" }, 400);
    result = await checkIos(attestation, keyId, challenge);
  }

  const { error: saveError } = await db.rpc("ts_app_check_save", {
    p_account: user.id, p_platform: body.action, p_verdict: result.verdict, p_detail: result.detail, p_app_version: text(body.app_version, 40),
  });
  if (saveError) throw new Error(saveError.message);
  return json({ ok: true });
}
