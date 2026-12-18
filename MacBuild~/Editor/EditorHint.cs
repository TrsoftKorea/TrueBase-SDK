using UnityEditor;
using UnityEngine;

namespace TrueBase.Editor.MacBuild
{
    /// <summary>입력칸 바로 아래에 늘 보이는 입력 안내 한 줄. 칸 이름 열만큼 들여 값 칸 아래에 맞춘다.</summary>
    internal static class EditorHint
    {
        private static GUIStyle _style;

        private static GUIStyle Style => _style ??= new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };

        public static void Draw(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth + 2 + EditorGUI.indentLevel * 15);
                EditorGUILayout.LabelField(text, Style);
            }
        }
    }
}
