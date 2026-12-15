using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>
    /// <c>TrueSoft &gt; Supabase &gt; 맥에서 빌드</c> — 깃허브에 올린 커밋 번호를 맥에 보내 맥이 빌드·업로드한다.
    /// 맥 접속 값은 PC 마다 따로 둔다.
    /// </summary>
    internal sealed class MacBuildWindow : EditorWindow
    {
        private const int ShownLines = 300;
        private const int ShownChars = 12000;

        private static readonly string[] PlatformNames = { "iOS", "안드로이드" };
        private static readonly string[] StoreNames = { "구글 플레이", "원스토어" };
        private static readonly string[] FormatNames = { "aab", "apk" };

        private bool _showMac;
        private string _buildNumber = "";
        private string _checkMessage;
        private bool _checkOk;
        private bool _checking;
        private Vector2 _scroll;
        private bool _follow = true;
        private Rect _logRect;
        private int _seenVersion = -1;
        private string _logText = "";
        private MacBuildJob _logJob;
        private double _nextRepaint;

        [MenuItem("TrueSoft/Supabase/맥에서 빌드")]
        public static void Open()
        {
            var window = GetWindow<MacBuildWindow>("맥에서 빌드");
            window.minSize = new Vector2(420, 460);
        }

        private void OnEnable()
        {
            _showMac = !MacBuildSettings.IsConfigured;
        }

        private void Update()
        {
            var job = MacBuildJob.Current;
            if (job == null)
                return;

            if (job.Version != _seenVersion)
            {
                _seenVersion = job.Version;
                RebuildLogText(job);
                Repaint();
            }
            else if (job.Running && EditorApplication.timeSinceStartup >= _nextRepaint)
            {
                // 움직이는 진행 막대. 너무 자주 그리지 않는다.
                _nextRepaint = EditorApplication.timeSinceStartup + 0.1;
                Repaint();
            }
        }

        private void OnGUI()
        {
            var job = MacBuildJob.Current;
            var running = job != null && job.Running;

            using (new EditorGUI.DisabledScope(running))
            {
                DrawMac();
                EditorGUILayout.Space(12);
                DrawOptions();
            }

            EditorGUILayout.Space(12);
            DrawRun(job, running);

            if (job != null)
            {
                EditorGUILayout.Space(8);
                DrawLog(job);
            }
        }

        private void DrawMac()
        {
            _showMac = EditorGUILayout.Foldout(_showMac, MacBuildSettings.IsConfigured ? "맥 연결  " + MacBuildSettings.Target : "맥 연결", true);
            if (!_showMac)
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                var host = EditorGUILayout.TextField("주소", MacBuildSettings.Host);
                var user = EditorGUILayout.TextField("계정", MacBuildSettings.User);
                var key = EditorGUILayout.TextField("접속 키", MacBuildSettings.KeyFile);
                Hint("비우면 이 PC 의 기본 키");
                var command = EditorGUILayout.TextField("맥 빌드 명령", MacBuildSettings.RemoteCommand);
                if (EditorGUI.EndChangeCheck())
                {
                    MacBuildSettings.Host = host;
                    MacBuildSettings.User = user;
                    MacBuildSettings.KeyFile = key;
                    MacBuildSettings.RemoteCommand = command;
                    _checkMessage = null;
                }
            }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_checking))
                {
                    if (GUILayout.Button(_checking ? "확인 중…" : "접속 확인", GUILayout.Width(100)))
                        Check();
                }
                if (GUILayout.Button("이 PC 등록", GUILayout.Width(100)))
                {
                    MacBuildConnection.RegisterThisPc();
                    GUIUtility.ExitGUI();
                }
            }

            if (!string.IsNullOrEmpty(_checkMessage))
                EditorGUILayout.HelpBox(_checkMessage, _checkOk ? MessageType.Info : MessageType.Warning);
        }

        private async void Check()
        {
            _checking = true;
            _checkMessage = null;
            try
            {
                var (ok, message) = await MacBuildConnection.CheckAsync();
                _checkOk = ok;
                _checkMessage = message;
            }
            catch (Exception e)
            {
                _checkOk = false;
                _checkMessage = e.Message;
            }
            finally
            {
                _checking = false;
                // 확인하는 사이 창이 닫혔을 수 있다.
                if (this != null)
                    Repaint();
            }
        }

        private void DrawOptions()
        {
            var platform = (MacBuildPlatform)EditorGUILayout.Popup("플랫폼", (int)MacBuildSettings.Platform, PlatformNames);
            if (platform != MacBuildSettings.Platform)
                MacBuildSettings.Platform = platform;

            string uploadLabel;
            var uploadable = true;
            if (platform == MacBuildPlatform.Android)
            {
                var store = (MacBuildStore)EditorGUILayout.Popup("스토어", (int)MacBuildSettings.Store, StoreNames);
                if (store != MacBuildSettings.Store)
                    MacBuildSettings.Store = store;
                var format = (MacBuildFormat)EditorGUILayout.Popup("파일 형식", (int)MacBuildSettings.Format, FormatNames);
                if (format != MacBuildSettings.Format)
                    MacBuildSettings.Format = format;

                uploadLabel = "플레이 내부 테스트 업로드";
                uploadable = store == MacBuildStore.Google && format == MacBuildFormat.Aab;
            }
            else
            {
                uploadLabel = "TestFlight 업로드";
            }

            using (new EditorGUI.DisabledScope(!uploadable))
            {
                var upload = EditorGUILayout.Toggle(uploadLabel, uploadable && MacBuildSettings.Upload);
                if (uploadable && upload != MacBuildSettings.Upload)
                    MacBuildSettings.Upload = upload;
            }
            if (!uploadable)
                Hint("파일만 만듭니다");

            _buildNumber = EditorGUILayout.TextField("빌드 번호", _buildNumber);
            Hint("비우면 스토어의 마지막 번호 + 1");
        }

        private void DrawRun(MacBuildJob job, bool running)
        {
            if (job != null && job.Uncommitted > 0)
                EditorGUILayout.HelpBox($"커밋하지 않은 변경 {job.Uncommitted}개는 이번 빌드에 들어가지 않습니다.", MessageType.Warning);

            if (running)
            {
                var rect = EditorGUILayout.GetControlRect(false, 20);
                EditorGUI.ProgressBar(rect, Mathf.PingPong((float)EditorApplication.timeSinceStartup * 0.5f, 1f), job.Stage);

                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("취소", GUILayout.Width(100)))
                        job.Cancel();
                }
                return;
            }

            if (job != null)
            {
                if (job.Succeeded)
                    EditorGUILayout.HelpBox(string.IsNullOrEmpty(job.Result) ? "끝났습니다." : job.Result, MessageType.Info);
                else if (job.Canceled)
                    EditorGUILayout.HelpBox(job.Error, MessageType.Info);
                else if (!string.IsNullOrEmpty(job.Error))
                    EditorGUILayout.HelpBox(job.Error, MessageType.Error);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("빌드 시작", GUILayout.Width(140), GUILayout.Height(28)))
                {
                    TryStartBuild();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void TryStartBuild()
        {
            int? number = null;
            var text = _buildNumber.Trim();
            if (text.Length > 0)
            {
                if (!int.TryParse(text, out var parsed) || parsed <= 0)
                {
                    EditorUtility.DisplayDialog("맥에서 빌드", "빌드 번호는 1 이상의 숫자로 넣으세요.", "확인");
                    return;
                }
                number = parsed;
            }

            if (!MacBuildSettings.IsConfigured)
            {
                _showMac = true;
                EditorUtility.DisplayDialog("맥에서 빌드", "맥 주소와 계정을 먼저 넣으세요.", "확인");
                return;
            }

            var platform = MacBuildSettings.Platform;
            var store = MacBuildSettings.Store;
            var format = MacBuildSettings.Format;
            var uploadable = platform == MacBuildPlatform.Ios || (store == MacBuildStore.Google && format == MacBuildFormat.Aab);
            var options = new MacBuildOptions
            {
                Platform = platform,
                Store = store,
                Format = format,
                Upload = uploadable && MacBuildSettings.Upload,
                BuildNumber = number,
            };

            if (MacBuildJob.Start(options))
            {
                _buildNumber = "";
                _follow = true;
            }
        }

        private void DrawLog(MacBuildJob job)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("로그", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(job.LogPath) && GUILayout.Button("로그 파일 열기", GUILayout.Width(110)))
                    EditorUtility.RevealInFinder(job.LogPath);
            }

            if (job != _logJob)
                RebuildLogText(job);

            // 사용자가 휠로 올려 읽기 시작하면 맨 아래 따라가기를 멈춘다.
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && _logRect.Contains(e.mousePosition) && e.delta.y < 0)
                _follow = false;

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            GUILayout.Label(_logText, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
            if (e.type == EventType.Repaint)
                _logRect = GUILayoutUtility.GetLastRect();

            if (_follow && job.Running)
                _scroll.y = float.MaxValue;

            if (!_follow && GUILayout.Button("최근 줄로", GUILayout.Width(100)))
            {
                _follow = true;
                _scroll.y = float.MaxValue;
            }
        }

        // 화면 글은 줄 수와 글자 수를 함께 자른다. IMGUI 글자 하나가 너무 길면 끝이 잘려 최근 줄이 안 보인다.
        private void RebuildLogText(MacBuildJob job)
        {
            _logJob = job;
            var lines = job.Lines;
            var text = string.Join("\n", lines.Skip(Math.Max(0, lines.Length - ShownLines)));
            if (text.Length > ShownChars)
            {
                var cut = text.IndexOf('\n', text.Length - ShownChars);
                text = cut >= 0 ? text.Substring(cut + 1) : text.Substring(text.Length - ShownChars);
            }
            _logText = text;
        }

        private static void Hint(string text)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth + 2);
                EditorGUILayout.LabelField(text, EditorStyles.miniLabel);
            }
        }
    }
}
