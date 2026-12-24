using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PreCompressedImageLoader.Encoding;
using UnityEditor;
using UnityEngine;

namespace PreCompressedImageLoader.Editor
{
    public class EncoderSetupWindow : EditorWindow
    {
        public const string MenuPath = "Tools/PreCompressed Image Loader/Encoder Setup";

        private static readonly EncoderTool[] Tools = { EncoderTool.Astcenc, EncoderTool.Nvcompress };

        private readonly Dictionary<EncoderTool, EncoderToolStatus> _status =
            new Dictionary<EncoderTool, EncoderToolStatus>();
        private readonly HashSet<EncoderTool> _checking = new HashSet<EncoderTool>();
        private CancellationTokenSource _cancellation;

        private void OnEnable() => CheckAll();

        private void OnDisable() => _cancellation?.Cancel();

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Third-party encoders", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "These tools aren't included in the package. Install them, then leave the path empty to search " +
                "(environment variable, PATH, default install location) or set the executable or its folder. " +
                "Paths are saved for this machine only.",
                MessageType.None);

            foreach (var tool in Tools)
            {
                EditorGUILayout.Space();
                DrawTool(tool);
            }

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(_checking.Count > 0))
            {
                if (GUILayout.Button(_checking.Count > 0 ? "Checking..." : "Check Again", GUILayout.Height(24)))
                {
                    CheckAll();
                }
            }
        }

        /// <summary>Opens the Encoder Setup window.</summary>
        [MenuItem(MenuPath)]
        public static void Open()
        {
            var window = GetWindow<EncoderSetupWindow>();
            window.titleContent = new GUIContent("Encoder Setup");
            window.minSize = new Vector2(460, 300);
        }

        /// <summary>Logs the status of both tools to the Console.</summary>
        [MenuItem("Tools/PreCompressed Image Loader/Log Encoder Status")]
        public static async void LogStatus()
        {
            try
            {
                foreach (var tool in Tools)
                {
                    var status = await EncoderToolSettings.CheckAsync(tool);
                    if (status.IsAvailable)
                    {
                        Debug.Log($"[PreCompressedImageLoader] {status}");
                    }
                    else
                    {
                        Debug.LogWarning($"[PreCompressedImageLoader] {status}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void DrawTool(EncoderTool tool)
        {
            string title = tool == EncoderTool.Astcenc ? "astcenc (ASTC)" : "nvcompress (DDS, NVIDIA Texture Tools)";

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                DrawStatus(tool);
                DrawPathField(tool);

                if (GUILayout.Button("Download page", EditorStyles.linkLabel))
                {
                    Application.OpenURL(EncoderTools.GetDownloadUrl(tool));
                }
            }
        }

        private void DrawStatus(EncoderTool tool)
        {
            if (_checking.Contains(tool))
            {
                EditorGUILayout.HelpBox("Checking...", MessageType.None);
            }
            else if (_status.TryGetValue(tool, out var status))
            {
                if (status.IsAvailable)
                {
                    string details = $"{status.Version}\n{status.Path}\nFound via {status.Source}.";
                    EditorGUILayout.HelpBox(details, MessageType.Info);
                }
                else
                {
                    EditorGUILayout.HelpBox(status.Problem, MessageType.Warning);
                }
            }
        }

        private void DrawPathField(EncoderTool tool)
        {
            string variable = tool == EncoderTool.Astcenc
                ? EncoderTools.AstcencPathVariable
                : EncoderTools.NvcompressPathVariable;
            string configured = EncoderToolSettings.GetConfiguredPath(tool);

            using (new EditorGUILayout.HorizontalScope())
            {
                var label = new GUIContent("Path", $"Executable or folder. Empty: {variable}, PATH, default install.");
                EditorGUI.BeginChangeCheck();
                string edited = EditorGUILayout.DelayedTextField(label, configured);
                if (EditorGUI.EndChangeCheck())
                {
                    SetPath(tool, edited);
                }

                if (GUILayout.Button("Browse", GUILayout.Width(64)))
                {
                    BrowseForTool(tool, configured);
                }

                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(configured)))
                {
                    if (GUILayout.Button("Clear", GUILayout.Width(48)))
                    {
                        SetPath(tool, string.Empty);
                    }
                }
            }
        }

        private void BrowseForTool(EncoderTool tool, string configured)
        {
            string startDirectory = string.IsNullOrEmpty(configured) ? string.Empty : Path.GetDirectoryName(configured);
            string extension = Application.platform == RuntimePlatform.WindowsEditor ? "exe" : string.Empty;
            string title = $"Select {EncoderTools.GetToolName(tool)}";
            string picked = EditorUtility.OpenFilePanel(title, startDirectory, extension);
            if (!string.IsNullOrEmpty(picked))
            {
                SetPath(tool, picked);
            }
        }

        private void SetPath(EncoderTool tool, string path)
        {
            EncoderToolSettings.SetConfiguredPath(tool, path?.Trim() ?? string.Empty);
            GUI.FocusControl(null);
            Check(tool);
        }

        private void CheckAll()
        {
            _cancellation?.Cancel();
            _cancellation = new CancellationTokenSource();
            foreach (var tool in Tools)
            {
                Check(tool);
            }
        }

        private async void Check(EncoderTool tool)
        {
            _cancellation ??= new CancellationTokenSource();
            var token = _cancellation.Token;

            _checking.Add(tool);
            Repaint();

            try
            {
                var status = await EncoderToolSettings.CheckAsync(tool, token);
                if (!token.IsCancellationRequested)
                {
                    _status[tool] = status;
                }
            }
            catch (OperationCanceledException)
            {
                // Window closed or re-checked.
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            finally
            {
                _checking.Remove(tool);
                if (this != null)
                {
                    Repaint();
                }
            }
        }
    }
}
