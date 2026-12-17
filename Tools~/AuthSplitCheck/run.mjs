// 플레이나누 병행 게임에서 이메일이 같은 구글·애플 로그인이 따로 남는지, 실제 인증 서버로 시험한다 — 사용법은 README.md.
// 가짜 로그인 제공자 둘을 띄울 서버 함수를 올리고 계정을 만든다. 버려도 되는 임시 프로젝트에서만 돈다.
import { generateKeyPairSync } from 'node:crypto'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { CLAUDE_MD, EMPTY, INSTALL_SQL, cli, cliJson, die, exitOnStop, failText, rowsOf, sqlFile, sqlText } from '../lib/supabase-cli.mjs'

exitOnStop()
const R = process.argv[2]
if (!/^[a-z]{20}$/.test(R ?? '')) die('임시 프로젝트의 ref(20자)를 주세요.')
if (readFileSync(CLAUDE_MD, 'utf8').includes(R)) die('CLAUDE.md 표에 있는 프로젝트입니다 — 게임에는 돌리지 않습니다.')
const found = cliJson(['projects', 'list'])
const project = (Array.isArray(found) ? found : found.projects ?? []).find((p) => (p.ref ?? p.id) === R)
if (!project?.name?.startsWith('temp-')) die('이름이 temp- 로 시작하는 임시 프로젝트에서만 돕니다: ' + (project?.name ?? '못 찾음'))
const U = `https://${R}.supabase.co/functions/v1/oidc`

const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: 2048 })
const prv = privateKey.export({ format: 'jwk' }), pub = publicKey.export({ format: 'jwk' })
const SERVER = `// 임시 시험용 — 가짜 로그인 제공자와 인증 서버 호출
const PRV=${JSON.stringify({...prv,alg:'RS256'})}; const PUB=${JSON.stringify({...pub,kid:'t',alg:'RS256',use:'sig'})};
const URL_=Deno.env.get('SUPABASE_URL')!;
const pick=(a:string,b:string)=>{const v=Deno.env.get(a); if(v) return v; const j=JSON.parse(Deno.env.get(b)||'{}'); return j.default ?? Object.values(j)[0]};
const SVC=pick('SUPABASE_SERVICE_ROLE_KEY','SUPABASE_SECRET_KEYS') as string, ANON=pick('SUPABASE_ANON_KEY','SUPABASE_PUBLISHABLE_KEYS') as string;
const b64=(d:Uint8Array|string)=>btoa(typeof d==='string'?unescape(encodeURIComponent(d)):String.fromCharCode(...d)).replace(/\\+/g,'-').replace(/\\//g,'_').replace(/=+$/,'');
const iss=(p:string)=>URL_+'/functions/v1/oidc/'+p;
const J=(o:unknown,s=200)=>new Response(JSON.stringify(o),{status:s,headers:{'content-type':'application/json'}});
async function token(p:string,sub:string,email:string|null,verified=true){const k=await crypto.subtle.importKey('jwk',PRV as JsonWebKey,{name:'RSASSA-PKCS1-v1_5',hash:'SHA-256'},false,['sign']);const now=Math.floor(Date.now()/1000);
 const h=b64(JSON.stringify({alg:'RS256',kid:'t',typ:'JWT'})),c=b64(JSON.stringify({iss:iss(p),aud:'test-client',sub,iat:now,exp:now+600,...(email?{email,email_verified:verified}:{})}));
 const s=new Uint8Array(await crypto.subtle.sign('RSASSA-PKCS1-v1_5',k,new TextEncoder().encode(h+'.'+c)));return h+'.'+c+'.'+b64(s)}
async function auth(path:string,body:unknown,bearer=ANON,key=ANON,method='POST'){const r=await fetch(URL_+'/auth/v1'+path,{method,headers:{apikey:key,authorization:'Bearer '+bearer,'content-type':'application/json'},body:body===null?undefined:JSON.stringify(body)});let d:any=null;try{d=await r.json()}catch{/**/}return{s:r.status,d}}
const brief=(r:any)=>({s:r.s,id:r.d?.user?.id??r.d?.id,email:r.d?.user?.email??r.d?.email,anon:r.d?.user?.is_anonymous,ids:(r.d?.user?.identities??r.d?.identities)?.length,err:r.d?.error_code??r.d?.code??r.d?.error,msg:r.d?.msg??r.d?.error_description,at:r.d?.access_token,rt:r.d?.refresh_token});
Deno.serve(async(req)=>{const u=new URL(req.url);const m=u.pathname.match(/oidc\\/([ab])\\/(.*)$/);
 if(m){if(m[2].startsWith('.well-known/openid-configuration'))return J({issuer:iss(m[1]),authorization_endpoint:iss(m[1])+'/auth',token_endpoint:iss(m[1])+'/token',userinfo_endpoint:iss(m[1])+'/userinfo',jwks_uri:iss(m[1])+'/jwks',id_token_signing_alg_values_supported:['RS256'],response_types_supported:['code'],subject_types_supported:['public'],scopes_supported:['openid','email']});if(m[2]==='jwks')return J({keys:[PUB]});return J({},404)}
 const q=await req.json().catch(()=>({})) as any;
 switch(q.do){
  case 'setup':{const out=[];for(const p of ['a','b'])out.push(brief0(await auth('/admin/custom-providers',{provider_type:'oidc',identifier:'custom:'+p,name:'fake '+p,client_id:'test-client',client_secret:'x',issuer:iss(p),enabled:true,email_optional:p==='b',skip_nonce_check:true,scopes:['openid','email']},SVC,SVC)));return J(out)}
  case 'login':return J(brief(await auth('/token?grant_type=id_token',{provider:'custom:'+q.p,id_token:await token(q.p,q.sub,q.email??null,q.verified??true),...(q.at?{link_identity:true}:{})},q.at??ANON)));
  case 'guest':return J(brief(await auth('/signup',{})));
  case 'refresh':return J(brief(await auth('/token?grant_type=refresh_token',{refresh_token:q.rt})));
  case 'user':return J(brief(await auth('/user',null,q.at,ANON,'GET')));
  case 'admin':return J({s:(await auth('/admin/users/'+q.id,null,SVC,SVC,'GET')).s,d:(await auth('/admin/users/'+q.id,null,SVC,SVC,'GET')).d});
  case 'delete':return J({s:(await auth('/admin/users/'+q.id,{},SVC,SVC,'DELETE')).s});
 }
 return J({},400)});
const brief0=(r:any)=>({s:r.s,identifier:r.d?.identifier,err:r.d?.error_code??r.d?.code,msg:r.d?.msg});
`

console.log('설치 파일 실행'); await sqlFile(R, INSTALL_SQL)
const work = join(EMPTY, 'authsplit'), fn = join(work, 'supabase', 'functions', 'oidc')
mkdirSync(fn, { recursive: true })
writeFileSync(join(fn, 'index.ts'), SERVER)
writeFileSync(join(work, 'supabase', 'config.toml'), 'project_id = "temp"\n[auth]\nenabled = true\nsite_url = "http://localhost:3000"\nenable_signup = true\nenable_anonymous_sign_ins = true\nenable_manual_linking = true\n')
for (const args of [['functions', 'deploy', 'oidc', '--project-ref', R, '--use-api', '--no-verify-jwt', '--yes'], ['config', 'push', '--project-ref', R, '--yes']]) {
  const r = cli(args, { workdir: work })
  if (!r.ok) die(args[0] + ' 실패\n' + failText(r))
}
const call=async(o)=>(await fetch(U,{method:'POST',body:JSON.stringify(o)})).json()
const sql=async(q)=>rowsOf(await sqlText(R,q))
let bad=0; const ck=(ok,w,x)=>{if(!ok)bad++;console.log((ok?'통과 ':'실패 ')+w+(ok?'':' '+JSON.stringify(x,(k,v)=>k==='at'||k==='rt'?undefined:v)))}
const L=(p,sub,email,at,verified)=>call({do:'login',p,sub,email,at,verified})
const t='t'+Date.now().toString(36); const m=(n)=>`${n}-${t}@example.com`
const setup = await call({ do: 'setup' })
if (!Array.isArray(setup) || setup.some((x) => x.s !== 201 && x.s !== 409 && x.s !== 422 && x.s !== 400)) die('가짜 로그인 제공자를 등록하지 못했습니다: ' + JSON.stringify(setup))
// 0 장치 없음: 합쳐지는 것이 실제로 재현되는지(대조)
await sql('update public.game_settings set playnanoo = false where id = 1')
await sql('drop trigger if exists trg_auth_identity_email_split on auth.identities')
await sql('drop trigger if exists trg_auth_user_email_split on auth.users')
let a=await L('a','a0'+t,m('x')), b=await L('b','b0'+t,m('x')); ck(a.s===200&&b.s===200&&a.id===b.id,'대조: 장치가 없으면 이메일이 같은 두 로그인이 한 계정으로 합쳐짐',[a,b]); const merged=a.id
const old=await L('a','a1'+t,m('y')); ck(old.s===200&&old.email===m('y'),'대조: 장치 전 계정은 이메일이 있음',old)
const g0=await call({do:'guest'}); const gl0=await L('a','a2'+t,m('w0'),g0.at); ck(gl0.s===200&&gl0.id===g0.id&&!gl0.anon,'대조: 장치 전 게스트 연동',gl0)
// 1 설치(병행 아님)
await sqlFile(R, INSTALL_SQL); a=await L('a','a3'+t,m('n')); b=await L('b','b3'+t,m('n')); ck(a.id===b.id&&a.s===200,'병행이 아닌 게임은 그대로 합쳐짐',[a,b])
// 2 병행 켬
await sql("update public.game_settings set playnanoo=true where id=1"); const left=await sql("select (select count(*) from auth.users where email is not null) u,(select count(*) from auth.identities where email is not null) i"); ck(left[0].u==0&&left[0].i==0,'병행을 켜면 있던 계정의 이메일이 옮겨짐',left)
let r=await L('a','a1'+t,m('y')); ck(r.s===200&&r.id===old.id,'있던 계정이 그대로 로그인됨',r); r=await call({do:'refresh',rt:old.rt}); ck(r.s===200&&r.id===old.id,'켜기 전에 받은 로그인도 갱신됨',r)
b=await L('b','b1'+t,m('y')); ck(b.s===200&&b.id!==old.id,'있던 계정과 이메일이 같은 다른 소셜은 새 계정',b); let b2=await L('b','b1'+t,m('y')); ck(b2.id===b.id&&b2.s===200,'그 계정으로 다시 로그인',b2); r=await L('a','a1'+t,m('y')); ck(r.id===old.id,'원래 계정도 그대로',r)
a=await L('a','a4'+t,m('z')); b=await L('b','b4'+t,m('z')); ck(a.s===200&&b.s===200&&a.id!==b.id,'새 계정끼리도 따로',[a,b]); r=await L('a','a4'+t,m('z')); const r2=await L('b','b4'+t,m('z')); ck(r.id===a.id&&r2.id===b.id,'둘 다 다시 로그인',[r,r2]); r=await call({do:'refresh',rt:b.rt}); ck(r.s===200&&r.id===b.id,'새 계정 로그인 갱신',r); r=await call({do:'user',at:a.at}); ck(r.s===200,'계정 조회',r)
// 3 게스트 연동
let g=await call({do:'guest'}); let l=await L('a','a5'+t,m('q'),g.at); ck(g.s===200&&l.s===200&&l.id===g.id&&l.anon===false,'게스트 연동',l); r=await L('a','a5'+t,m('q')); ck(r.id===g.id&&!r.anon,'연동한 계정으로 다시 로그인',r); b=await L('b','b5'+t,m('q')); ck(b.s===200&&b.id!==g.id,'연동한 계정과 이메일이 같은 다른 소셜은 새 계정',b)
g=await call({do:'guest'}); l=await L('a','a6'+t,m('z'),g.at); ck(l.s===200&&l.id===g.id&&l.anon===false,'이메일이 같은 계정이 이미 있어도 게스트 연동됨',l)
g=await call({do:'guest'}); l=await L('a','a5'+t,m('q'),g.at); ck(l.s>=400&&l.err==='identity_already_exists','이미 다른 계정의 소셜이면 연동 거절',l); r=await call({do:'refresh',rt:g.rt}); ck(r.s===200&&r.anon===true,'거절된 게스트는 그대로',r)
// 4 이미 합쳐져 있던 계정
a=await L('a','a0'+t,m('x')); b=await L('b','b0'+t,m('x')); ck(a.id===merged&&b.id===merged,'전에 합쳐진 계정은 그대로 한 계정',[a,b])
// 5 지운 뒤 다시 가입 · 이메일 없는 로그인 · 관리 조회
b=await L('b','b4'+t,m('z')); r=await call({do:'delete',id:b.id}); const b3=await L('b','b4'+t,m('z')); ck(r.s===200&&b3.s===200&&b3.id!==b.id,'지우고 다시 가입하면 새 계정',[r,b3])
r=await L('b','b7'+t,null); const r7=await L('b','b7'+t,null); ck(r.s===200&&r7.id===r.id,'이메일 없는 애플 로그인',r); r=await L('b','b7'+t,m('late')); ck(r.s===200&&r.id===r7.id,'나중에 이메일이 와도 같은 계정',r)
r=await call({do:'admin',id:old.id}); ck(r.s===200&&r.d.identities?.[0]?.identity_data?.contact_email===m('y'),'옮긴 이메일이 남아 있음',r.d?.identities)
// 6 병행 끔 → 되돌리기
await sql("update public.game_settings set playnanoo=false where id=1"); r=await L('a','a1'+t,m('y')); const r8=await L('b','b1'+t,m('y')); ck(r.id===old.id&&r8.s===200&&r8.id!==old.id,'병행을 꺼도 갈라진 계정은 각각 로그인됨',[r,r8])
console.log(bad ? `결과: 실패 ${bad}` : '결과: OK')
process.exitCode = bad ? 1 : 0
