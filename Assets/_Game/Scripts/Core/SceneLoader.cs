using UnityEngine;
using UnityEngine.SceneManagement;

namespace KurdiMart.Core
{
    public static class SceneNames
    {
        public const string MainMenu = "MainMenu";
        public const string City = "City";
    }

    public static class SceneLoader
    {
        public static void Load(string sceneName)
        {
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }

        public static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
