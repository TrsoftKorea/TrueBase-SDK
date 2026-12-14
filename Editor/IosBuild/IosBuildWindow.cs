using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TrueBase.Editor.IosBuild
{
    /// <summary>
    /// <c>TrueSoft &gt; Supabase &gt; iOS 빌드</c> — 이 PC 에서 Xcode 프로젝트를 만들어 맥에 보내고,
    /// 맥이 빌드·업로드까지 한다. 맥 접속 값은 PC 마다 따로 둔다.
    /// </summary>
    internal sealed class IosBuildWindow : EditorWindow
    {
        private const int ShownLines = 300;
        private const int ShownChars = 12000;

        private bool _showMac;
        private string _buildNumber = "";
        private string _checkMessage;
        private bool _checkOk;
        private bool _checking;
        private string _builderName;
        private bool _defaultBuilder;
        private Vector2 _scroll;
        private bool _follow = true;
        private Rect _logRect;
        private int _seenVersion = -1;
        private string _logText = "";
        private IosBuildJob _logJob;
        private double _nextRepaint;

        [MenuItem("TrueSoft/Supabase/iOS 빌드")]
        public static void Open()
        {
            var window = GetWindow<IosBuildWindow>("iOS 빌드");
            window.minSize = new Vector2(420, 420);
        }

        private void OnEnable()
        {
            _showMac = !IosBuildSettings.IsConfigured;
            try
            {
                var type = IosBuildJob.FindBuilderType();
                _defaultBuilder = type == null;
                _builderName = type == null ? "이 에디터에서 바로 빌드" : type.Name;
            }
            catch (Exception e)
            {
                _defaultBuilder = false;
                _builderName = e.Message;
            }
        }

        private void Update()
        {
            var job = IosBuildJob.Current;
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
                // 진행률을 모르는 단계의 움직이는 막대. 너무 자주 그리지 않는다.
                _nextRepaint = EditorApplication.timeSinceStartup + 0.1;
                Repaint();
            }
        }

        private void OnGUI()
        {
            var job = IosBuildJob.Current;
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
            _showMac = EditorGUILayout.Foldout(_showMac, IosBuildSettings.IsConfigured ? "맥 연결  " + IosBuildSettings.Target : "맥 연결", true);
            if (!_showMac)
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                var host = EditorGUILayout.TextField("주소", IosBuildSettings.Host);
                var user = EditorGUILayout.TextField("계정", IosBuildSettings.User);
                var key = EditorGUILayout.TextField("접속 키", IosBuildSettings.KeyFile);
                Hint("비우면 이 PC 의 기본 키");
                var root = EditorGUILayout.TextField("맥 작업 폴더", IosBuildSettings.RemoteRoot);
                var script = EditorGUILayout.TextField("맥 빌드 명령", IosBuildSettings.RemoteScript);
                if (EditorGUI.EndChangeCheck())
                {
                    IosBuildSettings.Host = host;
                    IosBuildSettings.User = user;
                    IosBuildSettings.KeyFile = key;
                    IosBuildSettings.RemoteRoot = root;
                    IosBuildSettings.RemoteScript = script;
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
                    IosBuildMac.RegisterThisPc();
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
                var (ok, message) = await IosBuildMac.CheckAsync();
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
            EditorGUILayout.LabelField("Xcode 만들기", _builderName);
            if (_defaultBuilder)
            {
                var blocked = DefaultXcodeBuilder.BlockReason();
                if (blocked != null)
                    EditorGUILayout.HelpBox(blocked, MessageType.Warning);
            }
            var upload = EditorGUILayout.Toggle("TestFlight 업로드", IosBuildSettings.Upload);
            if (upload != IosBuildSettings.Upload)
                IosBuildSettings.Upload = upload;
            _buildNumber = EditorGUILayout.TextField("빌드 번호", _buildNumber);
            Hint("비우면 맥 빌드 명령이 정함");
        }

        private void DrawRun(IosBuildJob job, bool running)
        {
            if (running)
            {
                var fraction = job.Fraction;
                var rect = EditorGUILayout.GetControlRect(false, 20);
                if (fraction >= 0f)
                    EditorGUI.ProgressBar(rect, fraction, $"{job.Stage}  {fraction * 100f:0}%");
                else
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
                    EditorGUILayout.HelpBox(job.Upload ? "업로드까지 끝났습니다." : "맥에 빌드를 만들었습니다.", MessageType.Info);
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
                    EditorUtility.DisplayDialog("iOS 빌드", "빌드 번호는 1 이상의 숫자로 넣으세요.", "확인");
                    return;
                }
                number = parsed;
            }

            string blocked = null;
            if (!IosBuildSettings.IsConfigured)
            {
                _showMac = true;
                blocked = "맥 주소와 계정을 먼저 넣으세요.";
            }
            else if (EditorApplication.isPlayingOrWillChangePlaymode)
                blocked = "플레이 모드를 끈 뒤 누르세요.";
            else if (EditorApplication.isCompiling)
                blocked = "컴파일이 끝난 뒤 누르세요.";
            else if (_defaultBuilder)
                blocked = DefaultXcodeBuilder.BlockReason();

            if (blocked != null)
            {
                EditorUtility.DisplayDialog("iOS 빌드", blocked, "확인");
                return;
            }

            // 기본 단계는 BuildPlayer 를 동기로 돌린다. 버튼 처리(OnGUI) 안에서 돌리면 레이아웃이 꼬이므로 다음 틱으로 넘긴다.
            var upload = IosBuildSettings.Upload;
            EditorApplication.delayCall += () =>
            {
                if (IosBuildJob.Start(upload, number))
                {
                    _buildNumber = "";
                    _follow = true;
                }
            };
        }

        private void DrawLog(IosBuildJob job)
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
            if (e.type == EventType.ScrollWheel && _logRect.Contains(e.mousePosition))
                _follow = e.delta.y > 0 && _follow;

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
        private void RebuildLogText(IosBuildJob job)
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
