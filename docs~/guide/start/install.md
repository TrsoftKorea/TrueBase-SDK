# 설치

Unity 프로젝트에 SDK를 넣습니다.

## 준비물

- Unity 2022.3 이상. 2022.3.62f2와 6000.3.9f1에서 컴파일을 확인했습니다
- PC에 설치된 Git. Package Manager가 Git 주소로 패키지를 받을 때 사용합니다

## 패키지 추가

1. 유니티 메뉴 **Window > Package Manager**를 엽니다.
2. 왼쪽 위 **+** 를 누르고 **Add package from git URL**을 고릅니다.
3. 아래 주소를 넣고 **Add**를 누릅니다.

```text
https://github.com/trsoftkorea/TrueSoft.Supabase.git
```

SDK가 사용하는 Newtonsoft.Json 패키지는 함께 설치됩니다. 설치가 끝나면 유니티 위쪽 메뉴에 **TrueSoft**가 생깁니다. 다음은 [프로젝트 생성](/guide/start/project)입니다.

## 버전 고르기 {#version}

주소 끝에 `#v` 와 버전 번호를 붙이면 그 버전을 받습니다. 붙이지 않으면 가장 최신 버전을 받습니다. 버전마다 달라지는 점은 [업데이트 내역](/guide/updates)을 참고하세요.

```text
https://github.com/trsoftkorea/TrueSoft.Supabase.git#v0.12.5
```

이미 설치한 게임은 `Packages/manifest.json` 의 `com.truesoft.supabase` 주소 끝 버전 번호를 바꾸면 그 버전으로 옮겨 갑니다. 버전 번호 없이 설치했으면 `Packages/packages-lock.json` 이 받은 시점의 버전에 묶여 있어 최신 버전이 나와도 저절로 바뀌지 않습니다.
