using System;
using UnityEditor;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>Small drawing helpers so every section of the window looks and explains itself the same way.</summary>
    internal static class KitUi
    {
        private static GUIStyle wrapped;
        private static GUIStyle title;
        private static GUIStyle link;

        public static GUIStyle Wrapped => wrapped ?? (wrapped = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = true });

        public static GUIStyle Title => title ?? (title = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 });

        public static GUIStyle Link => link ?? (link = new GUIStyle(EditorStyles.label)
        {
            wordWrap = true,
            richText = true,
            normal = { textColor = new Color(0.35f, 0.65f, 1f) },
            hover = { textColor = new Color(0.55f, 0.8f, 1f) },
        });

        /// <summary>A foldout section. <paramref name="state"/> is remembered per user.</summary>
        public static void Section(string key, string heading, string status, Color statusColor, Action body)
        {
            bool open = SessionState.GetBool("HoloKit.open." + key, false);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            bool now = EditorGUILayout.Foldout(open, heading, true, new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold, fontSize = 13 });
            if (!string.IsNullOrEmpty(status))
            {
                var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, normal = { textColor = statusColor } };
                GUILayout.Label(status, style);
            }
            EditorGUILayout.EndHorizontal();
            if (now != open)
            {
                SessionState.SetBool("HoloKit.open." + key, now);
            }

            if (now)
            {
                EditorGUILayout.Space(2);
                body();
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(3);
        }

        /// <summary>The "why does it work like this" explanation of a section: a folded box of text.</summary>
        public static void Why(string key, string text)
        {
            bool open = SessionState.GetBool("HoloKit.why." + key, false);
            bool now = EditorGUILayout.Foldout(open, "Why does it work like this?", true);
            if (now != open)
            {
                SessionState.SetBool("HoloKit.why." + key, now);
            }
            if (now)
            {
                EditorGUILayout.HelpBox(text, MessageType.None);
            }
        }

        public static void Text(string text) => GUILayout.Label(text, Wrapped);

        /// <summary>A clickable web address.</summary>
        public static void LinkButton(string label, string url)
        {
            Rect rect = GUILayoutUtility.GetRect(new GUIContent(label), Link);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            if (GUI.Button(rect, label, Link))
            {
                Application.OpenURL(url);
            }
        }

        public static readonly Color Good = new Color(0.4f, 0.85f, 0.4f);
        public static readonly Color Warn = new Color(1f, 0.75f, 0.3f);
        public static readonly Color Bad = new Color(1f, 0.45f, 0.4f);
        public static readonly Color Neutral = new Color(0.7f, 0.7f, 0.7f);
    }
}
