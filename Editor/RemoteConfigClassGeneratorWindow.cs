using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TrueBase.Unity;
using UnityEditor;
using UnityEngine;
using GC = TrueBase.Editor.GeneratorEditorCommon;

namespace TrueBase.Editor
{
    /// <summary>
    /// <c>remote_config</c> 테이블의 키·JSON을 읽어 Config 클래스를 생성하는 창.
    /// 이전에는 <c>SupabaseSettings</c> 인스펙터의 접이식 UI였으나 독립 창으로 분리했습니다.
    /// </summary>
    internal sealed class RemoteConfigClassGeneratorWindow : EditorWindow
    {
        private const string RcDialogTitle    = "원격 설정 클래스";
        private const string PrefsKeyRcClassName = "TrueBase.RemoteConfig.ClassName";
        private const string PrefsKeyRcCsvPath   = "TrueBase.RemoteConfig.CsvPath";

        private static List<RcKeyRow> _rcKeyList = new List<RcKeyRow>();
        private static int _rcKeyIndex;
        private static bool _rcKeysFetched;
        private static string _rcFetchError = "";
        private static List<RcEditableField> _rcFields = new List<RcEditableField>();
        private static bool _rcFieldsParsed;
        private static string _rcClassName = "";
        private static string _rcPreviewText = "";
        private static Vector2 _rcFieldScroll;
        private static Vector2 _rcPreviewScroll;

        [MenuItem("TrueSoft/TrueBase/원격 설정 클래스", priority = 22)]
        private static void Open()
        {
            var win = GetWindow<RemoteConfigClassGeneratorWindow>(true, "원격 설정 클래스 생성", true);
            win.minSize = new Vector2(560, 480);
            win.Show();
        }

        private void OnEnable()
        {
            _rcClassName    = "";
            _rcKeyList.Clear();
            _rcKeysFetched  = false;
            _rcFetchError   = "";
            _rcFields.Clear();
            _rcFieldsParsed = false;
            _rcPreviewText  = "";
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "운영 콘솔의 원격 설정에서 키를 골라, 그 값을 담을 클래스를 생성합니다.",
                MessageType.Info);

            var settings = LoadSettings();
            var ready = GC.DrawConnectionSetup(settings, needsSecret: true);

            EditorGUILayout.Space(4);
            using (new EditorGUI.DisabledScope(!ready))
            {
                if (GUILayout.Button("키 목록 가져오기", GUILayout.Height(26)))
                    FetchRcKeys(settings);
            }

            GC.DrawFetchError(_rcFetchError, () => { var s = LoadSettings(); if (s != null) FetchRcKeys(s); });

            if (_rcKeysFetched)
            {
                if (_rcKeyList.Count > 0)
                {
                    EditorGUILayout.Space(4);
                    var keyNames = _rcKeyList.Select(r => r.Key).ToArray();
                    var prevIdx  = _rcKeyIndex;
                    _rcKeyIndex  = EditorGUILayout.Popup("키 선택", _rcKeyIndex, keyNames);
                    if (_rcKeyIndex != prevIdx)
                    {
                        _rcFields.Clear();
                        _rcFieldsParsed = false;
                        _rcPreviewText  = "";
                        _rcClassName    = ClassNameFor(_rcKeyList[_rcKeyIndex].Key);
                    }

                    EditorGUILayout.Space(2);
                    if (GUILayout.Button("필드 목록 가져오기", GUILayout.Height(24)))
                        ParseRcFields();
                }
                else
                {
                    EditorGUILayout.HelpBox("원격 설정 키가 없습니다. 운영 콘솔 원격 설정에서 먼저 만드세요.", MessageType.Warning);
                }
            }

            if (_rcFieldsParsed && _rcFields.Count > 0)
            {
                EditorGUILayout.Space(6);
                DrawRcFieldList();

                EditorGUILayout.Space(8);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("CSV로 저장하기", "지금 설정을 CSV 파일로 저장합니다. 엑셀에서 한꺼번에 고칠 수 있습니다."), GUILayout.Height(24)))
                        EditorApplication.delayCall += ExportRcFieldsCsv;
                    if (GUILayout.Button(new GUIContent("CSV 불러오기", "고친 CSV 파일의 설정을 표에 반영합니다."), GUILayout.Height(24)))
                        EditorApplication.delayCall += ImportRcFieldsCsv;
                }
                EditorGUILayout.Space(2);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var rcCsvPath = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
                    EditorGUILayout.LabelField("CSV 위치",
                        string.IsNullOrEmpty(rcCsvPath) ? "처음 저장할 때 선택" : rcCsvPath, EditorStyles.miniLabel);
                    if (GUILayout.Button(new GUIContent("위치 변경", "CSV 파일 위치를 바꿉니다."), GUILayout.Height(18), GUILayout.Width(70)))
                        EditorApplication.delayCall += PickRcCsvPath;
                    if (GUILayout.Button(new GUIContent("열기", "CSV 파일을 엽니다."), GUILayout.Height(18), GUILayout.Width(48)))
                        EditorApplication.delayCall += OpenRcCsv;
                }

                var rcUnresolved = CollectUnresolvedRcFieldPaths();
                if (rcUnresolved.Count > 0)
                    EditorGUILayout.HelpBox(
                        "유니티가 찾지 못한 타입: " + string.Join(", ", rcUnresolved)
                        + "\n철자가 맞으면 그대로 생성해도 됩니다. 틀리면 컴파일 오류가 납니다.",
                        MessageType.Warning);

                EditorGUILayout.Space(4);
                EditorGUI.BeginChangeCheck();
                _rcClassName = EditorGUILayout.TextField("클래스명", _rcClassName);
                EditorHint.Draw(GeneratorEditorCommon.ClassNameHint);
                if (EditorGUI.EndChangeCheck())
                    ProjectPrefs.SetString(ClassNamePrefsKey(_rcKeyList[_rcKeyIndex].Key), _rcClassName);

                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_rcClassName)))
                    {
                        if (GUILayout.Button("소스 생성", GUILayout.Height(26)))
                            BuildRcPreview();
                    }
                    using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_rcPreviewText)))
                    {
                        if (GUILayout.Button("저장", GUILayout.Height(26)))
                            SaveRcToProject();
                    }
                }
            }

            if (!string.IsNullOrEmpty(_rcPreviewText))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("미리보기", EditorStyles.boldLabel);
                using (var sv = new EditorGUILayout.ScrollViewScope(_rcPreviewScroll, GUILayout.ExpandHeight(true)))
                {
                    _rcPreviewScroll = sv.scrollPosition;
                    var w = EditorGUIUtility.currentViewWidth - 32f;
                    var h = EditorStyles.textArea.CalcHeight(new GUIContent(_rcPreviewText), w);
                    EditorGUILayout.SelectableLabel(_rcPreviewText, EditorStyles.textArea,
                        GUILayout.Width(w), GUILayout.Height(Mathf.Max(h, 48f)));
                }
            }
        }

        private static string ClassNamePrefsKey(string key) => PrefsKeyRcClassName + "." + key;

        /// <summary>키마다 따로 정하는 클래스 이름. 이 창에서 고친 이름, 이미 만든 클래스의 이름, 키로 지은 이름 순으로 씁니다.</summary>
        private static string ClassNameFor(string key)
        {
            var saved = ProjectPrefs.GetString(ClassNamePrefsKey(key), "");
            if (!string.IsNullOrWhiteSpace(saved))
                return saved;

            foreach (var type in TypeCache.GetTypesWithAttribute<RemoteConfigKeyAttribute>())
                if (Attribute.GetCustomAttribute(type, typeof(RemoteConfigKeyAttribute)) is RemoteConfigKeyAttribute a && a.Key == key
                    && RemoteConfigClassGenerator.FindGeneratedClassPath(type.Name) != null)
                    return type.Name;

            return GeneratorTypeCatalog.ToPascalCase(key) + "Config";
        }

        private static SupabaseSettings LoadSettings() => Resources.Load<SupabaseSettings>("SupabaseSettings");

        private static string ResolveRcClrType(RcEditableField f)
            => f.TypeIndex == GeneratorTypeCatalog.CustomTypeIndex
                ? (string.IsNullOrWhiteSpace(f.CustomType) ? "string" : f.CustomType.Trim())
                : GeneratorTypeCatalog.TypeOptions[f.TypeIndex];

        private static void DrawRcFieldList()
        {
            float rcField = Mathf.Max(160f, (EditorGUIUtility.currentViewWidth - 42f) * 0.45f);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("필드", EditorStyles.miniLabel, GUILayout.MinWidth(rcField));
                EditorGUILayout.LabelField("포함", EditorStyles.miniLabel, GUILayout.Width(34));
                EditorGUILayout.LabelField("타입", EditorStyles.miniLabel, GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
            }

            var rowHeight  = EditorGUIUtility.singleLineHeight + 2f;
            var listHeight = Mathf.Min(_rcFields.Count * rowHeight + 4f, 280f);

            using (var sv = new EditorGUILayout.ScrollViewScope(_rcFieldScroll, GUILayout.Height(listHeight)))
            {
                _rcFieldScroll = sv.scrollPosition;
                foreach (var f in _rcFields)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    using (new EditorGUI.DisabledScope(!f.Include))
                    {
                        if (f.Depth > 0) GUILayout.Space(f.Depth * 12f);

                        if (f.IsObjectNode)
                        {
                            var nodeLabel = f.JsonKey + " → " + f.NestedClassName;
                            EditorGUILayout.LabelField(new GUIContent(nodeLabel, f.FullPath), EditorStyles.boldLabel, GUILayout.MinWidth(rcField));
                            using (new EditorGUI.DisabledScope(true))
                                EditorGUILayout.Toggle(f.Include, GUILayout.Width(20));
                            EditorGUILayout.LabelField("중첩 객체", EditorStyles.miniLabel, GUILayout.ExpandWidth(true));
                        }
                        else
                        {
                            var resolvedType = ResolveRcClrType(f);
                            var error = f.TypeUnresolved;
                            var warn  = !error && f.IsAmbiguous;
                            var style = error ? GC.ErrorStyle : warn ? GC.AmbiguousStyle : EditorStyles.label;

                            var fieldLabel = error ? "✕ " + f.JsonKey : warn ? "⚠ " + f.JsonKey : f.JsonKey;
                            EditorGUILayout.LabelField(new GUIContent(fieldLabel, f.FullPath), style, GUILayout.MinWidth(rcField));

                            using (new EditorGUI.DisabledScope(true))
                                EditorGUILayout.Toggle(f.Include, GUILayout.Width(20));

                            var typeTooltip = error ? resolvedType + "\n유니티가 찾지 못한 타입입니다. 철자가 맞으면 그대로 생성해도 됩니다."
                                            : warn  ? resolvedType + "\n짐작한 타입입니다. 다르면 CSV에서 고치세요."
                                            : resolvedType;
                            EditorGUILayout.LabelField(new GUIContent(resolvedType, typeTooltip), style, GUILayout.ExpandWidth(true));
                        }
                    }
                }
            }
        }

        private static void FetchRcKeys(SupabaseSettings settings)
        {
            var previousKey = _rcKeyIndex >= 0 && _rcKeyIndex < _rcKeyList.Count ? _rcKeyList[_rcKeyIndex].Key : null;
            _rcKeyList.Clear();
            _rcKeysFetched  = false;
            _rcFetchError   = "";
            _rcFields.Clear();
            _rcFieldsParsed = false;
            _rcPreviewText  = "";

            try
            {
                EditorUtility.DisplayProgressBar(RcDialogTitle, "키 목록을 가져오는 중…", 0.4f);
                _rcKeyList     = RemoteConfigClassGenerator.FetchConfigRows(settings.projectUrl, GC.GetGeneratorToken(), settings.timeoutSeconds);
                _rcKeyIndex    = Math.Max(0, _rcKeyList.FindIndex(k => k.Key == previousKey));
                _rcClassName   = _rcKeyList.Count > 0 ? ClassNameFor(_rcKeyList[_rcKeyIndex].Key) : "";
                _rcKeysFetched = true;
            }
            catch (Exception e)
            {
                _rcFetchError = GC.DescribeFetchError(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static void ParseRcFields()
        {
            _rcFields.Clear();
            _rcFieldsParsed = false;
            _rcPreviewText  = "";

            if (_rcKeyList.Count == 0 || _rcKeyIndex < 0 || _rcKeyIndex >= _rcKeyList.Count) return;

            var row = _rcKeyList[_rcKeyIndex];

            if (string.IsNullOrWhiteSpace(_rcClassName))
                _rcClassName = ClassNameFor(row.Key);

            _rcFields = RemoteConfigClassGenerator.ParseJsonToFields(row.ValueJson, row.FieldMeta);
            if (_rcFields.Count == 0)
            {
                EditorUtility.DisplayDialog(RcDialogTitle, "이 키에 필드가 없습니다. 운영 콘솔 원격 설정에서 값을 확인하세요.", "확인");
                return;
            }

            var existing = RemoteConfigClassGenerator.TryLoadExistingFieldTypes(_rcClassName);
            if (existing.Count > 0)
            {
                var keyCount = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var f in _rcFields)
                {
                    if (f.IsObjectNode) continue;
                    keyCount[f.JsonKey] = keyCount.TryGetValue(f.JsonKey, out var c) ? c + 1 : 1;
                }

                foreach (var f in _rcFields)
                {
                    if (f.IsObjectNode) continue;
                    if (keyCount.TryGetValue(f.JsonKey, out var cnt) && cnt > 1) continue;
                    if (!existing.TryGetValue(f.JsonKey, out var et)) continue;

                    var idx = Array.IndexOf(GeneratorTypeCatalog.TypeOptions, et);
                    if (idx >= 0)
                    {
                        f.TypeIndex   = idx;
                        f.IsAmbiguous = false;
                    }
                    else
                    {
                        f.TypeIndex   = GeneratorTypeCatalog.CustomTypeIndex;
                        f.CustomType  = et;
                        f.IsAmbiguous = false;
                        if      (GC.TryParseDictionaryTypes(et, out _, out _)) f.JsonCategory = FieldTypeCategory.Json;
                        else if (GC.TryParseListType(et, out _) || GC.TryParseArrayType(et, out _)) f.JsonCategory = FieldTypeCategory.Array;
                    }
                }
            }

            ValidateRcFieldTypes();
            _rcFieldsParsed = true;
        }

        private static void BuildRcPreview()
        {
            if (_rcKeyList.Count == 0 || _rcKeyIndex < 0 || _rcKeyIndex >= _rcKeyList.Count) return;

            var row = _rcKeyList[_rcKeyIndex];
            var ns  = EditorSettings.projectGenerationRootNamespace?.Trim() ?? "";
            try
            {
                _rcPreviewText = RemoteConfigClassGenerator.GenerateSource(_rcFields, _rcClassName, row.Key, ns, row.Description);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog(RcDialogTitle, e.Message, "확인");
            }
        }

        private static void SaveRcToProject()
        {
            var existing = RemoteConfigClassGenerator.FindGeneratedClassPath(_rcClassName);
            var folder = existing == null ? "Assets" : Path.GetDirectoryName(existing);
            var path = EditorUtility.SaveFilePanelInProject("원격 설정 클래스 저장", _rcClassName + ".cs", "cs", "", folder);
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.WriteAllText(path, _rcPreviewText, new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(path);
                var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                if (asset != null) EditorGUIUtility.PingObject(asset);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog(RcDialogTitle, e.Message, "확인");
            }
        }

        private static void ExportRcFieldsCsv()
        {
            if (_rcFields.Count == 0)
            {
                EditorUtility.DisplayDialog(RcDialogTitle, "먼저 '필드 목록 가져오기'를 누르세요.", "확인");
                return;
            }

            var path = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
            if (string.IsNullOrEmpty(path))
            {
                path = EditorUtility.SaveFilePanel("원격 설정 CSV 저장", "", "remote_config_fields.csv", "csv");
                if (string.IsNullOrEmpty(path)) return;
            }

            var sb = new System.Text.StringBuilder();
            sb.Append("필드,타입,포함\n");
            foreach (var f in _rcFields)
            {
                sb.Append(GC.CsvEscape(f.FullPath)).Append(',')
                  .Append(GC.CsvEscape(f.IsObjectNode ? "(중첩 객체)" : ResolveRcClrType(f))).Append(',')
                  .Append(f.Include ? "1" : "0").Append('\n');
            }

            try
            {
                // 한글 헤더가 엑셀에서 깨지지 않도록 BOM 포함 UTF-8로 저장
                File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
                ProjectPrefs.SetString(PrefsKeyRcCsvPath, path);
                Debug.Log($"[Supabase] 원격 설정 CSV 저장: 필드 {_rcFields.Count}개, {path}");
            }
            catch (Exception e) { EditorUtility.DisplayDialog(RcDialogTitle, "CSV를 저장하지 못했습니다.\n" + e.Message, "확인"); }
        }

        private static void ImportRcFieldsCsv()
        {
            if (_rcFields.Count == 0)
            {
                EditorUtility.DisplayDialog(RcDialogTitle, "먼저 '필드 목록 가져오기'를 누르세요.", "확인");
                return;
            }

            var path = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                path = EditorUtility.OpenFilePanel("원격 설정 CSV 불러오기", "", "csv");
                if (string.IsNullOrEmpty(path)) return;
            }
            ProjectPrefs.SetString(PrefsKeyRcCsvPath, path);

            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (Exception e) { EditorUtility.DisplayDialog(RcDialogTitle, "CSV를 읽지 못했습니다.\n" + e.Message, "확인"); return; }

            var byPath = new Dictionary<string, RcEditableField>(StringComparer.Ordinal);
            foreach (var f in _rcFields) byPath[f.FullPath] = f;

            int applied = 0;
            var unknown = new List<string>();
            bool firstRow = true;

            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var cells = GC.ParseCsvLine(raw);
                if (cells.Count == 0) continue;

                if (firstRow)
                {
                    firstRow = false;
                    if (GC.IsRcHeaderRow(cells[0])) continue;
                }

                var fieldPath = cells[0].Trim();
                if (string.IsNullOrEmpty(fieldPath)) continue;
                if (!byPath.TryGetValue(fieldPath, out var f)) { unknown.Add(fieldPath); continue; }

                if (!f.IsObjectNode && cells.Count > 1 && !string.IsNullOrWhiteSpace(cells[1]) && cells[1].Trim() != "(중첩 객체)")
                    ApplyClrTypeToRcField(f, cells[1].Trim());
                if (cells.Count > 2 && !string.IsNullOrWhiteSpace(cells[2])) f.Include = GC.ParseBool(cells[2].Trim(), f.Include);
                applied++;
            }

            ValidateRcFieldTypes();
            _rcPreviewText = "";

            Debug.Log($"[Supabase] 원격 설정 CSV 불러오기: 필드 {applied}개, {path}");
            GC.ReportImportIssues(RcDialogTitle, applied, unknown, CollectUnresolvedRcFieldPaths());
        }

        private static void PickRcCsvPath()
        {
            var remembered = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
            var dir  = string.IsNullOrEmpty(remembered) ? "" : (Path.GetDirectoryName(remembered) ?? "");
            var name = string.IsNullOrEmpty(remembered) ? "remote_config_fields.csv" : Path.GetFileName(remembered);
            var path = EditorUtility.SaveFilePanel("CSV 파일 위치 변경", dir, name, "csv");
            if (string.IsNullOrEmpty(path)) return;
            ProjectPrefs.SetString(PrefsKeyRcCsvPath, path);
            Debug.Log($"[Supabase] 원격 설정 CSV 위치: {path}");
        }

        private static void OpenRcCsv()
        {
            var path = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                ExportRcFieldsCsv();
                path = ProjectPrefs.GetString(PrefsKeyRcCsvPath, "");
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            }
            EditorUtility.OpenWithDefaultApp(path);
        }

        private static void ApplyClrTypeToRcField(RcEditableField f, string type)
        {
            var idx = Array.IndexOf(GeneratorTypeCatalog.TypeOptions, type);
            if (idx >= 0)
            {
                f.TypeIndex = idx;
            }
            else
            {
                f.TypeIndex  = GeneratorTypeCatalog.CustomTypeIndex;
                f.CustomType = type;
                if (GC.TryParseDictionaryTypes(type, out _, out _)) f.JsonCategory = FieldTypeCategory.Json;
                else if (GC.TryParseListType(type, out _) || GC.TryParseArrayType(type, out _)) f.JsonCategory = FieldTypeCategory.Array;
            }
            f.IsAmbiguous = false;
        }

        private static List<string> CollectUnresolvedRcFieldPaths()
        {
            var names = new List<string>();
            foreach (var f in _rcFields)
                if (f.Include && !f.IsObjectNode && f.TypeUnresolved)
                    names.Add(f.FullPath);
            return names;
        }

        private static void ValidateRcFieldTypes()
        {
            var cache = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var f in _rcFields)
                f.TypeUnresolved = !f.IsObjectNode
                                   && f.TypeIndex == GeneratorTypeCatalog.CustomTypeIndex
                                   && !GeneratorTypeCatalog.IsResolvableClrType(f.CustomType, cache);
        }
    }
}
