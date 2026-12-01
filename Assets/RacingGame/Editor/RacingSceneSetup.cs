using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RacingGame.EditorTools
{
    /// <summary>
    /// Editor helper: creates the race scene (Assets/RacingGame/Scenes/RaceTrack.unity) with a RaceManager
    /// and adds it to Build Settings. Runs automatically the first time the project is opened,
    /// and is also available from the menu  Racing Game > Create Race Scene.
    /// </summary>
    [InitializeOnLoad]
    public static class RacingSceneSetup
    {
        const string SceneFolder = "Assets/RacingGame/Scenes";
        const string ScenePath = SceneFolder + "/RaceTrack.unity";

        static RacingSceneSetup()
        {
            EditorApplication.delayCall += AutoCreate;
        }

        static void AutoCreate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(ScenePath)) return;
            if (SessionState.GetBool("RacingGame.SetupAttempted", false)) return;
            SessionState.SetBool("RacingGame.SetupAttempted", true);
            CreateScene();
        }

        [MenuItem("Racing Game/Create Race Scene")]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(SceneFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("RaceManager");
            go.AddComponent<RaceManager>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("[Racing Game] Scene created at " + ScenePath + " — press Play to race!");
        }

        [MenuItem("Racing Game/Open Race Scene")]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath)) { CreateScene(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
