using System.IO;
using TrueBase.Unity;
using TrueBase.Unity.Config;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrueBase.Editor
{
    /// <summary>
    /// <c>TrueSoft &gt; TrueBase</c> 메뉴 — SDK 초기 설정 도구.
    /// <c>SupabaseSettings</c> 에셋과 씬의 <c>SupabaseRuntime</c> 오브젝트를 만듭니다.
    /// </summary>
    public static class SupabaseSetupMenu
    {
        // 에셋은 반드시 Resources 하위에 있어야 런타임 자동 부트스트랩이 로드할 수 있음.
        private const string DefaultFolder = "Assets/Resources";
        private const string AssetName = "SupabaseSettings.asset";

        /// <summary><c>Assets/Resources/SupabaseSettings.asset</c>을 만들고(이미 있으면 재사용) 선택·핑합니다.</summary>
        [MenuItem("TrueSoft/TrueBase/설정", priority = 0)]
        public static void CreateSettingsAsset()
        {
            var settings = GetOrCreateSettingsAsset();
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        /// <summary>
        /// 현재 씬에 <c>SupabaseRuntime</c> 컴포넌트를 가진 오브젝트를 만들고 Settings 에셋을 연결합니다.
        /// 씬에 이미 있으면 새로 만들지 않고 그 오브젝트를 선택만 합니다.
        /// </summary>
        [MenuItem("TrueSoft/TrueBase/씬에 런타임 추가", priority = 1)]
        public static void CreateRuntimeObjectInScene()
        {
            // 꺼진 오브젝트까지 본다 — 빼고 찾으면 이미 있는데 하나 더 만든다.
            var existing = Object.FindFirstObjectByType<SupabaseRuntime>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Selection.activeObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log(existing.isActiveAndEnabled
                    ? "[Supabase] 씬에 런타임 오브젝트가 이미 있습니다: " + existing.name
                    : "[Supabase] 씬에 꺼진 런타임 오브젝트가 있습니다. 켜야 동작합니다: " + existing.name, existing);
                return;
            }

            var settings = GetOrCreateSettingsAsset();

            var go = new GameObject("SupabaseSDK");
            Undo.RegisterCreatedObjectUndo(go, "씬에 런타임 추가");

            var runtime = go.AddComponent<SupabaseRuntime>();
            var so = new SerializedObject(runtime);
            var settingsProp = so.FindProperty("settings");
            settingsProp.objectReferenceValue = settings;
            so.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeObject = go;
            EditorGUIUtility.PingObject(go);
            EditorSceneManager.MarkSceneDirty(go.scene);

            Debug.Log("[Supabase] 씬에 런타임 오브젝트를 만들었습니다: " + go.name);
        }

        /// <summary>게임이 읽는 설정 에셋을 반환하고, 없으면 <c>Assets/Resources</c>에 새로 만듭니다.</summary>
        private static SupabaseSettings GetOrCreateSettingsAsset()
        {
            // 게임이 읽는 방법 그대로 찾는다 — 다른 Resources 폴더에 있는 것을 두고 하나 더 만들지 않게.
            var loaded = Resources.Load<SupabaseSettings>(Path.GetFileNameWithoutExtension(AssetName));
            if (loaded != null)
                return loaded;

            if (Directory.Exists(DefaultFolder) == false)
                Directory.CreateDirectory(DefaultFolder);

            var assetPath = Path.Combine(DefaultFolder, AssetName).Replace("\\", "/");

            var settings = ScriptableObject.CreateInstance<SupabaseSettings>();
            AssetDatabase.CreateAsset(settings, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[Supabase] 설정 에셋을 만들었습니다: " + assetPath);
            return settings;
        }
    }
}