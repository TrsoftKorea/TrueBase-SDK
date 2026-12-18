// app-verify 의 App Attest 증명서 확인을 Node 로 시험한다.
//
//   node Tools~/AppAttestCheck/run.mjs                 시험
//   node Tools~/AppAttestCheck/run.mjs --sample <글자> <앱 ID>   그 글자로 만든 가짜 증명서를 JSON 으로 출력(배포한 함수에 보내 볼 때)
//
// index.ts 의 apple-jws·app-attest 구간을 그대로 떼어 내 돌린다. 가짜 인증서는 돌릴 때마다 openssl 로 만든다.
// 진짜와 같은 짝으로 만든다: 루트 P-384 → 중간 P-384(SHA-384 서명) → 리프 P-256(중간의 P-384 키로 SHA-256 서명).
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import crypto from "node:crypto";
import { execFileSync } from "node:child_process";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const src = fs.readFileSync(path.join(here, "..", "..", "Samples~", "DatabaseSetup", "EdgeFunctions", "app-verify", "index.ts"), "utf8").replace(/\r\n/g, "\n");
const section = (name) => {
  const a = src.indexOf(`BEGIN ${name} `), b = src.indexOf(`END ${name} `);
  if (a < 0 || b < 0) throw new Error(`${name} 구간 표시를 찾지 못했습니다.`);
  return src.slice(src.indexOf("\n", a) + 1, src.lastIndexOf("\n", b));
};
const work = fs.mkdtempSync(path.join(os.tmpdir(), "app-attest-check-"));
process.on("exit", () => fs.rmSync(work, { recursive: true, force: true }));
fs.writeFileSync(path.join(work, "attest.mts"),
  'import { Buffer } from "node:buffer";\nimport { createPublicKey, verify as verifySignature } from "node:crypto";\n' + section("apple-jws") + "\n" + section("app-attest"));
const { verifyAppAttest, NotGenuineError } = await import(pathToFileURL(path.join(work, "attest.mts")).href);

const ossl = (...args) => execFileSync("openssl", args, { cwd: work, stdio: ["ignore", "pipe", "pipe"] });
const sha = (...b) => crypto.createHash("sha256").update(Buffer.concat(b.map((x) => Buffer.from(x)))).digest();
const der = (pem) => ossl("x509", "-in", pem, "-outform", "DER");

for (const name of ["root", "root2", "inter"]) ossl("ecparam", "-name", "secp384r1", "-genkey", "-noout", "-out", `${name}.key`);
for (const name of ["root", "root2"])
  ossl("req", "-new", "-x509", "-key", `${name}.key`, "-subj", "/CN=Fake Root", "-days", "3650", "-sha384", "-addext", "basicConstraints=critical,CA:TRUE", "-out", `${name}.pem`);
fs.writeFileSync(path.join(work, "ca.cnf"), "[ca]\nbasicConstraints = critical,CA:TRUE,pathlen:0\n");
ossl("req", "-new", "-key", "inter.key", "-subj", "/CN=Fake CA 1", "-out", "inter.csr");
ossl("x509", "-req", "-in", "inter.csr", "-CA", "root.pem", "-CAkey", "root.key", "-CAcreateserial", "-days", "3000", "-sha384", "-extfile", "ca.cnf", "-extensions", "ca", "-out", "inter.pem");

// CBOR 쓰기 — 증명서에 나오는 종류만
const head = (major, n) => n < 24 ? Buffer.from([major << 5 | n]) : n < 256 ? Buffer.from([major << 5 | 24, n]) : Buffer.from([major << 5 | 25, n >> 8, n & 255]);
const cbor = (v) => typeof v === "string" ? Buffer.concat([head(3, Buffer.byteLength(v)), Buffer.from(v)])
  : Buffer.isBuffer(v) ? Buffer.concat([head(2, v.length), v])
  : Array.isArray(v) ? Buffer.concat([head(4, v.length), ...v.map(cbor)])
  : Buffer.concat([head(5, Object.keys(v).length), ...Object.entries(v).flatMap(([k, x]) => [cbor(k), cbor(x)])]);

let made = 0;
function make({ challenge = "c".repeat(64), appId = "TEAM123456.com.example.game", counter = 0, aaguid = "appattest\0\0\0\0\0\0\0", tamper } = {}) {
  const id = `leaf${made++}`;
  ossl("ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", `${id}.key`);
  ossl("req", "-new", "-key", `${id}.key`, "-subj", "/CN=Fake Leaf", "-out", `${id}.csr`);
  const point = ossl("ec", "-in", `${id}.key`, "-pubout", "-outform", "DER").subarray(-65);
  const keyId = sha(point);
  const count = Buffer.alloc(4);
  count.writeUInt32BE(counter);
  const authData = Buffer.concat([sha(Buffer.from(appId)), Buffer.from([0x40]), count, Buffer.from(aaguid, "latin1"), Buffer.from([0, 32]), keyId, Buffer.from([0xa0])]);
  const nonce = sha(authData, sha(Buffer.from(challenge)));
  fs.writeFileSync(path.join(work, `${id}.cnf`),
    `[leaf]\nbasicConstraints = critical,CA:FALSE\n1.2.840.113635.100.8.2 = ASN1:SEQUENCE:n\n[n]\nv = EXPLICIT:1,FORMAT:HEX,OCTETSTRING:${nonce.toString("hex")}\n`);
  ossl("x509", "-req", "-in", `${id}.csr`, "-CA", "inter.pem", "-CAkey", "inter.key", "-CAcreateserial", "-days", "3", "-sha256", "-extfile", `${id}.cnf`, "-extensions", "leaf", "-out", `${id}.pem`);
  const parts = { leaf: der(`${id}.pem`), inter: der("inter.pem"), authData, keyId };
  tamper?.(parts);
  return {
    attestationB64: cbor({ fmt: "apple-appattest", attStmt: { x5c: [parts.leaf, parts.inter], receipt: Buffer.alloc(300, 7) }, authData: parts.authData }).toString("base64"),
    keyIdB64: parts.keyId.toString("base64"), challenge, appIds: ["TEAM123456.com.other.game", "TEAM123456.com.example.game"],
  };
}

if (process.argv[2] === "--sample") {
  const m = make({ challenge: process.argv[3], appId: process.argv[4] });
  console.log(JSON.stringify({ key_id: m.keyIdB64, attestation: m.attestationB64 }));
  process.exit(0);
}

const fakeRoot = { rootCertificateB64: der("root.pem").toString("base64") };
let failed = 0;
async function expect(name, input, want, options = fakeRoot) {
  let got;
  try { got = `통과:${(await verifyAppAttest(input, options)).environment}`; }
  catch (e) { got = `${e instanceof NotGenuineError ? "가짜" : "못 읽음"}:${e.message}`; }
  const ok = got === want;
  if (!ok) failed++;
  console.log(`${ok ? "OK  " : "FAIL"} ${name} → ${got}${ok ? "" : `  (기대: ${want})`}`);
}

await expect("정상(배포 앱)", make(), "통과:production");
await expect("정상(개발 중인 앱)", make({ aaguid: "appattestdevelop" }), "통과:sandbox");
await expect("애플 루트로 보면 가짜", make(), "가짜:chain_not_apple", {});
await expect("다른 루트", make(), "가짜:chain_not_apple", { rootCertificateB64: der("root2.pem").toString("base64") });
await expect("다른 팀이 다시 서명한 앱", make({ appId: "OTHERTEAM1.com.example.game" }), "가짜:app_id_mismatch");
await expect("다른 글자로 만든 증명서", { ...make(), challenge: "d".repeat(64) }, "가짜:nonce_mismatch");
await expect("다른 키 번호", { ...make(), keyIdB64: sha(Buffer.from("x")).toString("base64") }, "가짜:key_mismatch");
await expect("이미 쓴 키", make({ counter: 3 }), "가짜:counter_not_zero");
await expect("모르는 환경", make({ aaguid: "somethingelse\0\0\0" }), "가짜:aaguid_unknown");
await expect("앱 정보만 바꿔치기", make({ tamper: (p) => { p.authData = Buffer.concat([sha(Buffer.from("TEAM123456.com.other.game")), p.authData.subarray(32)]); } }), "가짜:nonce_mismatch");
await expect("인증서 내용 바꿔치기", make({ tamper: (p) => { p.leaf = Buffer.from(p.leaf); p.leaf[60] ^= 1; } }), "가짜:leaf_signature_invalid");
await expect("유효 기간이 지난 인증서", make(), "가짜:cert_expired", { ...fakeRoot, at: Date.now() + 10 * 86_400_000 });
await expect("빈 값", { ...make(), attestationB64: "" }, "못 읽음:cbor_malformed");
await expect("길이를 속인 값", { ...make(), attestationB64: Buffer.from([0x5a, 0xff, 0xff, 0xff, 0xff]).toString("base64") }, "못 읽음:cbor_truncated");

console.log(failed ? `\n${failed}건 실패` : "\n모두 통과");
process.exit(failed ? 1 : 0);
