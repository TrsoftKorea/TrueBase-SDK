using System.Collections.Generic;
using TrueBase.Unity;
using UnityEditor;

namespace TrueBase.Editor
{
    /// <summary>
    /// <c>SupabaseSettings</c> 커스텀 인스펙터.
    /// 기본 설정 필드에 더해 클래스 생성기가 공유하는 생성기 토큰 입력을 제공합니다.
    /// <para>
    /// 클래스 생성 UI는 별도 창으로 분리되어 있습니다 — <c>TrueSoft > Supabase > 클래스 생성 > …</c>.
    /// 생성기 토큰은 여기서 입력하면 EditorPrefs에 저장되어 각 생성기 창이 공유합니다.
    /// </para>
    /// </summary>
    [CustomEditor(typeof(SupabaseSettings))]
    public sealed class SupabaseSettingsEditor : UnityEditor.Editor
    {
        private static string _token = "";

        // 칸 아래에 늘 보이는 입력 안내 — 무엇을 어떤 형식으로 넣는지.
        private static readonly Dictionary<string, string> Hints = new Dictionary<string, string>
        {
            ["projectUrl"] = "운영 콘솔 설정 › 서비스 연결 › Supabase 의 Project URL. https:// 로 시작하는 주소",
            ["publishableKey"] = "같은 곳의 Publishable Key 를 그대로 붙여 넣기",
            ["googleWebClientId"] = "Google Cloud 콘솔의 웹 애플리케이션 클라이언트 ID. 숫자-영문.apps.googleusercontent.com 형식. Google 로그인을 안 쓰면 비움",
            ["googleIosClientId"] = "Google Cloud 콘솔의 iOS 클라이언트 ID. 위와 같은 형식. iOS 에서 Google 로그인을 쓸 때만",
            ["timeoutSeconds"] = "1 이상 정수, 초 단위",
            ["urgentSaveCooldownSeconds"] = "0 이상, 초 단위. 소수 가능",
            ["normalSaveCooldownSeconds"] = "0 이상, 초 단위. 소수 가능",
            ["lazySaveCooldownSeconds"] = "0 이상, 초 단위. 소수 가능",
            ["defaultMailExpirationDays"] = "1 이상 정수, 일 단위",
            ["mailPollingIntervalSeconds"] = "0 이상 정수, 초 단위. 0 이면 새 우편을 저절로 확인하지 않음",
            ["defaultServerCode"] = "운영 콘솔 게임 서버의 서버 코드를 그대로. 대소문자 구분",
            ["customerCenterUrl"] = "https:// 로 시작하는 주소. 보통 그대로 둠",
            ["firebaseProjectId"] = "Firebase 콘솔 › 프로젝트 설정 › 일반의 프로젝트 ID",
            ["firebaseAndroidAppId"] = "같은 화면 내 앱(Android)의 앱 ID. 1:숫자:android:영숫자 형식",
            ["firebaseApiKey"] = "같은 화면의 웹 API 키. AIza 로 시작",
            ["firebaseSenderId"] = "Firebase 콘솔 › 프로젝트 설정 › 클라우드 메시징의 발신자 ID. 숫자만",
            ["pushAndroidIcon"] = "흰색 그림에 배경이 투명한 96×96 PNG",
        };

        private void OnEnable()
        {
            _token = GeneratorEditorCommon.GetGeneratorToken();
        }

        public override void OnInspectorGUI()
        {
            // DrawDefaultInspector 대신 직접 이터레이션 — publishableKey 뒤에 생성기 토큰 삽입
            serializedObject.Update();
            var prop = serializedObject.GetIterator();
            var enterChildren = true;
            while (prop.NextVisible(enterChildren))
            {
                enterChildren = false;
                using (new EditorGUI.DisabledScope(prop.propertyPath == "m_Script"))
                    EditorGUILayout.PropertyField(prop, true);
                if (Hints.TryGetValue(prop.name, out var hint))
                    EditorHint.Draw(hint);

                if (prop.name == "publishableKey")
                    DrawGeneratorTokenField();
            }
            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawGeneratorTokenField()
        {
            EditorGUI.BeginChangeCheck();
            _token = EditorGUILayout.PasswordField("생성기 토큰", _token);
            if (EditorGUI.EndChangeCheck())
                GeneratorEditorCommon.SetGeneratorToken(_token);
            EditorHint.Draw(GeneratorEditorCommon.TokenHint);
        }
    }
}
