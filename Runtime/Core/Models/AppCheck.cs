using System;

namespace TrueBase.Core.Models
{
    /// <summary><c>app-verify</c> Edge Function 요청. 정품 앱 확인 시작(<c>start</c>)과 기기가 만든 증명 보내기(<c>android</c>·<c>ios</c>).</summary>
    [Serializable]
    internal sealed class AppCheckRequest
    {
        public string action;
        public string token;
        public string key_id;
        public string attestation;
        public string error;
        public string app_version;
    }

    /// <summary><c>app-verify</c> Edge Function 응답. 판정은 돌려주지 않는다.</summary>
    [Serializable]
    internal sealed class AppCheckResponse
    {
        public bool ok;
        public string challenge;
        public string google_project_number;
        public string reason;
    }
}
