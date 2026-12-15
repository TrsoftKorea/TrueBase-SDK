# 고객센터 웹

플레이어가 보는 고객센터·계정 삭제·약관 페이지. 주소는 https://support.truesoft.kr 이고, Cloudflare Pages `truebase-support` 에 콘솔과 함께 배포된다(`.github/workflows/admin-deploy.yml`).

- 주소의 `?p=<프로젝트 ref>` 로 어느 게임인지 정한다. `?p=` 없이 들어오면 게임 목록이 나오고, 고르면 그 게임의 고객센터로 간다.
- 가짜 데이터로 띄우기: 미리보기 설정 `support-mock` → http://localhost:4175/?mock=1 (게임 목록은 `?mock=1&games=1`).

## app-ads.txt

`public/app-ads.txt` 가 사이트 맨 위(`/app-ads.txt`)에 그대로 나간다. 애드몹이 스토어의 개발자 웹사이트 주소에서 이 파일을 읽어 광고 계정을 확인한다.

- 한 줄에 광고 계정 하나. 다른 게임이 다른 애드몹 계정을 쓰면 줄을 더한다 — 같은 계정이면 더할 것이 없다.
- BOM(파일 맨 앞 보이지 않는 글자) 없는 UTF-8 로 둔다.
- 글자 파일(`text/plain`)로 나가게 `public/_headers` 에 적어 두었다. 파일이 빠지면 그 주소에 앱 화면(HTML)이 나가 애드몹이 못 읽는다.

배포 뒤 확인 — 브라우저로 https://support.truesoft.kr/app-ads.txt 를 열면 줄이 그대로 보여야 하고, PowerShell 에서는:

```powershell
(Invoke-WebRequest "https://support.truesoft.kr/app-ads.txt" -UseBasicParsing).Headers["Content-Type"]
```

`text/plain; charset=utf-8` 이 나오면 된다(`text/html` 이면 파일이 빠진 것). 애드몹 반영은 최대 24시간 걸린다 — 애드몹의 app-ads.txt 화면에서 「업데이트 확인」(Check for updates)을 누르면 다시 읽는다.

## 도메인

`support.truesoft.kr` 은 Cloudflare Pages 「Custom domains」에 붙인 하위 도메인이고, 카페24 DNS 의 CNAME 레코드(호스트 `support` → `truebase-support.pages.dev`)가 가리킨다. 옛 주소 https://truebase-support.pages.dev 도 같은 사이트라 계속 열린다.

하위 도메인으로 둔 까닭 — 맨 앞 도메인(`truesoft.kr`)을 붙이려면 네임서버를 Cloudflare 로 옮겨 메일 등 그 도메인의 다른 설정까지 옮겨야 한다. 애드몹은 하위 도메인을 먼저 보고 없으면 맨 앞 도메인을 보므로 하위 도메인으로 충분하다(애드몹 도움말 「Set up an app-ads.txt file for your app」).

### 함정

- **Cloudflare 등록이 먼저다.** 「Workers & Pages」 → `truebase-support` → 「Custom domains」에 등록하지 않고 DNS 만 가리키면 접속 오류(522)가 난다.
- **카페24 에 `*.truesoft.kr` 와일드카드 레코드가 있다.** 그래서 CNAME 을 넣기 전에도 `support.truesoft.kr` 를 조회하면 이미 있는 것처럼 보인다. 연결됐는지는 조회가 아니라 위 「배포 뒤 확인」(app-ads.txt 가 `text/plain` 으로 나오는지)으로 본다.
- **웹 로그인은 사이트 주소에 묶여 있다.** 브라우저로 연 고객센터·계정 삭제 화면의 구글·애플 로그인은 각 게임의 구글 웹 클라이언트 「승인된 자바스크립트 원본」과 애플 Services ID 의 도메인·반환 URL 에 이 주소가 있어야 한다. 등록 방법은 콘솔 「설정 › 서비스 연결」의 Google 로그인·Sign in with Apple 안내에 있다. 옛 주소를 이미 등록한 게임은 그대로 둬도 된다 — 옛 주소로 들어온 사람도 로그인된다.
