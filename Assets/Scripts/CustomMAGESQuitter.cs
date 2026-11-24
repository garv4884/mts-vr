using UnityEngine;
using UnityEngine.SceneManagement;
using MAGES.ComponentLibrary;

public class CustomMAGESQuitter : IApplicationQuitter
{
    // This attribute makes this method run automatically when the game starts
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        // Tell MAGES to use this script whenever a "Quit" button is pressed
        ApplicationQuitterManager.Quitter = new CustomMAGESQuitter();
    }

    public void ApplicationQuit()
    {
        // Instead of quitting the app, load the MainMenu / EmptyScene
        SceneManager.LoadScene("EmptyScene");
    }
}
