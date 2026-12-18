# TrueBase Mac Build

유니티 에디터의 메뉴 하나로 맥에 출시용 빌드를 맡기고 스토어에 올립니다. 깃허브에 올린 커밋 번호를 ssh로 맥에 보내면, 맥이 그 커밋을 받아 iOS·Android로 빌드하고 TestFlight·Google Play 내부 테스트에 올립니다.

## 설치

Package Manager의 **Add package from git URL**에 아래 주소를 넣습니다.

```text
https://github.com/TrsoftKorea/TrueBase-MacBuild.git#v0.1.0
```

메뉴는 **TrueSoft › 맥에서 빌드**입니다. 쓰는 법은 [맥에서 빌드 가이드](https://base.truesoft.kr/docs/guide/start/mac-build.html)를 참고하세요.

## 업데이트 내역

### 0.1.0

- TrueBase SDK 0.12.6 의 「맥에서 빌드」 창을 따로 떼어 낸 첫 버전
- 맥 연결 값을 맥 빌드 토큰으로 받음
- 게임 빌드 설정(빌드 함수·Apple 팀), Android 서명·업로드 키 등록
- 게임에 빌드 함수가 없어도 기본 빌드 함수로 빌드, 맥에 없는 유니티 버전은 맥이 설치
- 맥 빌드 명령을 패키지에 담아 창이 맥에 설치
