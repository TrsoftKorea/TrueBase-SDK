using UnityEngine;

namespace TrueBase.Unity
{
    /// <summary>
    /// Supabase 프로젝트의 "공통 설정값"을 담는 에셋입니다.
    /// </summary>
    /// <remarks>
    /// 이 에셋은 프로젝트 전역에서 재사용되는 정적 값(서버 주소, 키, 기본 옵션)만 정의합니다.
    /// 씬 실행 정책(자동 복원, 폴링 주기 등)은 <see cref="Config.SupabaseRuntime"/>에서 제어합니다.
    /// 런타임에서는 <c>Resources/SupabaseSettings</c> 이름으로 로드되므로 경로·파일명을 맞춰야 합니다.
    /// <see cref="Supabase.SignInWithGoogleAsync()"/> 호출 시 Android는 <see cref="googleWebClientId"/>, iOS는 <see cref="googleIosClientId"/>를 읽습니다.
    /// </remarks>
    [CreateAssetMenu(fileName = "SupabaseSettings", menuName = "TrueSoft/TrueBase/설정")]
    public sealed class SupabaseSettings : ScriptableObject
    {
        [Header("프로젝트 연결")]
        [Label("Project URL")]
        [Tooltip("게임이 접속할 서버 주소입니다.")]
        public string projectUrl;

        [Label("Publishable Key")]
        [Tooltip("게임이 서버에 접속할 때 쓰는 공개 키입니다.")]
        public string publishableKey;

        [Header("로그인")]
        [Label("Google 웹 클라이언트 ID")]
        [Tooltip("Android의 Google 로그인에 씁니다.")]
        public string googleWebClientId;

        [Label("Google iOS 클라이언트 ID")]
        [Tooltip("iOS의 Google 로그인에 씁니다.")]
        public string googleIosClientId;

        [Header("기본")]
        [Label("호출 결과 로그")]
        [Tooltip("SDK 함수의 결과와 1분마다의 저장 요약을 유니티 Console에 남깁니다.")]
        public bool enableApiResultLogs = true;

        [Label("요청 제한 시간")]
        [Tooltip("요청 하나가 이 시간 안에 답을 받지 못하면 시간 초과로 봅니다.")]
        [Min(1)]
        public int timeoutSeconds = 30;

        [Header("플레이어 데이터 저장 주기")]
        [Label("짧게")]
        [Tooltip("저장 주기를 「짧게」로 정한 필드가 바뀐 뒤 저장하기까지 기다리는 시간입니다. 여러 곳에서 드물게 바뀌는 값에 씁니다.")]
        [Min(0f)]
        public float urgentSaveCooldownSeconds = 1f;

        [Label("보통")]
        [Tooltip("저장 주기를 따로 정하지 않은 필드가 바뀐 뒤 저장하기까지 기다리는 시간입니다.")]
        [Min(0f)]
        public float normalSaveCooldownSeconds = 5f;

        [Label("길게")]
        [Tooltip("저장 주기를 「길게」로 정한 필드가 바뀐 뒤 저장하기까지 기다리는 시간입니다. 방치 보상처럼 자주 바뀌는 값에 씁니다.")]
        [Min(0f)]
        public float lazySaveCooldownSeconds = 30f;

        [Header("게임 서버")]
        [Label("기본 서버 코드")]
        [Tooltip("플레이어가 들어갈 서버를 따로 정하지 않았을 때 쓰는 서버입니다.")]
        public string defaultServerCode = "GLOBAL";

        [Header("고객센터")]
        [Label("고객센터 주소")]
        [Tooltip("고객센터를 열면 게임 안 창에 보이는 페이지입니다.")]
        public string customerCenterUrl = "https://support.truesoft.kr";

        [Header("푸시 알림")]
        [Label("푸시 알림 사용")]
        [Tooltip("켜면 빌드에 푸시 알림 기능이 들어갑니다. 끄면 기기가 푸시 알림을 받도록 등록할 수 없습니다.")]
        public bool pushEnabled;

        [Label("Firebase 프로젝트 ID")]
        [Tooltip("Android 푸시 알림에 씁니다.")]
        public string firebaseProjectId = "";

        [Label("Firebase Android 앱 ID")]
        [Tooltip("Android 푸시 알림에 씁니다.")]
        public string firebaseAndroidAppId = "";

        [Label("Firebase 웹 API 키")]
        [Tooltip("Android 푸시 알림에 씁니다.")]
        public string firebaseApiKey = "";

        [Label("Firebase 발신자 ID")]
        [Tooltip("Android 푸시 알림에 씁니다.")]
        public string firebaseSenderId = "";

        [Label("Android 알림 아이콘")]
        [Tooltip("상태 표시줄에 보이는 작은 아이콘입니다. 비우면 흰 네모로 보일 수 있습니다.")]
        public Texture2D pushAndroidIcon;


        /// <summary>
        /// 인스펙터 값을 Core 계층의 <see cref="SupabaseOptions"/>로 변환합니다. 범위를 벗어난 값은 최소값으로 보정합니다.
        /// </summary>
        public SupabaseOptions ToOptions()
        {
            return new SupabaseOptions
            {
                ProjectURL = projectUrl,
                PublishableKey = publishableKey,
                TimeoutSeconds = timeoutSeconds,
                DefaultServerCode = string.IsNullOrWhiteSpace(defaultServerCode) ? "GLOBAL" : defaultServerCode.Trim(),
            };
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(projectUrl))
                Debug.LogWarning("[SupabaseSettings] Project URL이 비어 있습니다.", this);
            if (string.IsNullOrWhiteSpace(publishableKey))
                Debug.LogWarning("[SupabaseSettings] Publishable Key가 비어 있습니다.", this);
        }
#endif
    }
}
