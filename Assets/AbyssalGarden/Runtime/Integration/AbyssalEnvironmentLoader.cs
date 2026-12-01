// Loads the Abyssal Garden environment scene (a scene holding only the AbyssalWorld object) additively, next to
// the scene with the player and camera. Put it on an empty GameObject in the player's scene.
//
// In the Editor the environment scene does not have to be in Build Settings. In a built player it must be
// (File > Build Profiles > Scene List), otherwise this logs an error and nothing is loaded.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AbyssalGarden
{
    [AddComponentMenu("Abyssal Garden/Abyssal Environment Loader")]
    public class AbyssalEnvironmentLoader : MonoBehaviour
    {
        [Tooltip("Project path of the environment scene, e.g. Assets/DeepOcean/Scenes/AbyssalEnvironment.unity")]
        public string environmentScenePath = "Assets/DeepOcean/Scenes/AbyssalEnvironment.unity";

        void Awake()
        {
            if (string.IsNullOrEmpty(environmentScenePath)) return;
            // already open (for example both scenes open together in the Editor): nothing to do
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).path == environmentScenePath) return;
#if UNITY_EDITOR
            if (SceneUtility.GetBuildIndexByScenePath(environmentScenePath) < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(environmentScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
                return;
            }
#endif
            if (SceneUtility.GetBuildIndexByScenePath(environmentScenePath) < 0)
            {
                Debug.LogError("[Abyssal Garden] '" + environmentScenePath + "' is not in Build Settings, so the environment cannot load in a build. " +
                               "Add it in File > Build Profiles > Scene List.");
                return;
            }
            SceneManager.LoadSceneAsync(environmentScenePath, LoadSceneMode.Additive);
        }
    }
}
