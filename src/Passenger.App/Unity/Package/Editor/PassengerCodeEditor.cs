using System;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.CodeEditor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>Passenger as one of the Unity Editor's External Script Editors (Preferences, External Tools): a script opened
    /// goes to the Passenger window linked to the project, else starts Passenger on the project at the script's line, which a
    /// Passenger running hands to its window; the project's solution and projects are Unity's own where it compiles through
    /// MSBuild, else written as the Visual Studio Editor package writes them (<see cref="ProjectFiles"/>).</summary>
    public sealed partial class PassengerCodeEditor : IExternalCodeEditor
    {
        private const string Name = "Passenger";

        /// <summary>The preference that says the person was offered Passenger for this project, once.</summary>
        private static string OfferedKey => $"Passenger.Offered.{PassengerLink.Project}";

        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                CodeEditor.Register(new PassengerCodeEditor());
                EditorApplication.delayCall += Offer;
            }
        }

        /// <summary>Offers the person Passenger as the External Script Editor, once a project, where another is chosen and a
        /// Passenger is found; never where nobody sees the editor.</summary>
        private static void Offer()
        {
            if (Application.isBatchMode || PassengerPrograms.IsPassenger(CodeEditor.CurrentEditorInstallation) || EditorPrefs.GetBool(OfferedKey)
                || PassengerPrograms.Found().FirstOrDefault() is not string program)
            {
                return;
            }
            EditorPrefs.SetBool(OfferedKey, true);
            if (EditorUtility.DisplayDialog(Name, "Open this project's scripts in Passenger? Passenger then plays, pauses and stops this editor and shows its console. "
                + "You can change it in Preferences, External Tools.", "Use Passenger", "Not Now"))
            {
                CodeEditor.SetExternalScriptEditor(program);
            }
        }

        public CodeEditor.Installation[] Installations =>
            PassengerPrograms.Found().Select(program => new CodeEditor.Installation { Name = Name, Path = program }).ToArray();

        public void Initialize(string editorInstallationPath)
        {
        }

        public bool TryGetInstallationForPath(string editorPath, out CodeEditor.Installation installation)
        {
            installation = PassengerPrograms.IsPassenger(editorPath) ? new CodeEditor.Installation { Name = Name, Path = editorPath } : default;
            return PassengerPrograms.IsPassenger(editorPath);
        }

        public void OnGUI()
        {
            EditorGUILayout.LabelField(PassengerLink.Linked ? "Connected to the Passenger window open on this project" : "No Passenger window open on this project is connected",
                EditorStyles.miniLabel);
            if (ProjectFiles.ByUnity)
            {
                EditorGUILayout.LabelField("Unity's MSBuild compilation writes this project's solution and projects", EditorStyles.miniLabel);
            }
            else if (GUILayout.Button("Regenerate project files", GUILayout.Width(252)))
            {
                ProjectFiles.Sync();
            }
        }

        public void SyncIfNeeded(string[] addedFiles, string[] deletedFiles, string[] movedFiles, string[] movedFromFiles, string[] importedFiles) =>
            ProjectFiles.SyncIfNeeded(addedFiles.Union(deletedFiles).Union(movedFiles).Union(movedFromFiles).ToArray(), importedFiles);

        public void SyncAll() => ProjectFiles.Sync();

        public bool OpenProject(string filePath = "", int line = -1, int column = -1)
        {
            if (!string.IsNullOrEmpty(filePath) && !ProjectFiles.Takes(filePath))
            {
                return false;
            }
            ProjectFiles.SyncIfMissing();
            string file = string.IsNullOrEmpty(filePath) ? string.Empty : System.IO.Path.GetFullPath(filePath);
            JsonObject asked = new JsonObject { ["file"] = file, ["line"] = line, ["column"] = column };
            if (PassengerLink.Ask("open", asked, TimeSpan.FromSeconds(5)) is JsonObject)
            {
                return true;
            }
            string program = PassengerPrograms.IsPassenger(CodeEditor.CurrentEditorInstallation) ? CodeEditor.CurrentEditorInstallation
                : PassengerPrograms.Found().FirstOrDefault();
            return program is not null && PassengerPrograms.Start(program, PassengerLink.Project, file, line, column);
        }
    }
}
