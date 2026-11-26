using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

public class PoseManager : MonoBehaviour
{

    [Header("ポーズメニュー")]
    [SerializeField] private GameObject pauseMenu;

    [Header("最初にフォーカスするボタン（コントローラー用）")]
    [SerializeField] private GameObject firstSelectedButton;

    public bool IsPaused => (pauseMenu != null && pauseMenu.activeSelf) || (ShoppingManager.Instance != null && ShoppingManager.Instance.IsOpen);

    private float inputBlockEndTime = 0f;
    public bool IsTransitioning { get; private set; } = false;

    public bool IsInputBlocked => (pauseMenu != null && pauseMenu.activeSelf) || (ShoppingManager.Instance != null && ShoppingManager.Instance.IsOpen) || IsTransitioning || Time.unscaledTime < inputBlockEndTime;

    /// <summary>入力が止まっている理由を、ログ用に短い文字列で返す。</summary>
    public string DescribeInputBlock()
    {
        return $"pauseMenu={(pauseMenu != null && pauseMenu.activeSelf)} shopOpen={(ShoppingManager.Instance != null && ShoppingManager.Instance.IsOpen)} transitioning={IsTransitioning} blockTimer={Mathf.Max(0f, inputBlockEndTime - Time.unscaledTime):F1}";
    }

    public void TogglePause(InputAction.CallbackContext context)
    {
        if (SceneLoader.Instance != null && SceneLoader.Instance.IsLoading) return;
        if (ShoppingManager.Instance != null && ShoppingManager.Instance.IsOpen) return;

        if (pauseMenu.activeSelf)
        {
            if (context.performed)
                ResumeGame();
        }
        else
        {
            if (context.performed)
                PauseGame();
        }
    }

    private void PauseGame()
    {
        GameLogger.Event("Pause");
        Time.timeScale = 0f; 
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.PlaySE("つるはしで掘る1");
            SoundManager.Instance.StopLoopSE();
        }
        if (HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
        }
        pauseMenu.SetActive(true); 

        if (firstSelectedButton != null && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(firstSelectedButton);
        }
    }

    public void ResumeGame()
    {
        GameLogger.Event("Resume");
        Time.timeScale = 1f; 
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySE("つるはしで掘る3");
        pauseMenu.SetActive(false); 
        inputBlockEndTime = Time.unscaledTime + 0.1f; 
    }

    public void ReturnToTitle()
    {
        GameLogger.Event("ReturnToTitle");
        StartCoroutine(ReturnToTitleCoroutine());
    }

    private IEnumerator ReturnToTitleCoroutine()
    {
        IsTransitioning = true; 

        if (SoundManager.Instance != null) SoundManager.Instance.PlaySE("つるはしで掘る1");
        yield return new WaitForSecondsRealtime(0.1f);
        Time.timeScale = 1f; 

        SceneManager.LoadScene("01_Title"); 
    }

    public void GoToResult()
    {
        StartCoroutine(GoToResultCoroutine());
    }

    private IEnumerator GoToResultCoroutine()
    {
        IsTransitioning = true; 

        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.PlaySE("つるはしで掘る1");
            SoundManager.Instance.StopBGM();
        }

        yield return new WaitForSecondsRealtime(0.1f);
        Time.timeScale = 1f; 

        SceneManager.LoadScene("Money Exchange"); 

    }

    public void QuitGame()
    {
        StartCoroutine (QuitGameCoroutine());
    }

    public IEnumerator QuitGameCoroutine()
    {
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySE("つるはしで掘る1");
        yield return new WaitForSecondsRealtime(0.1f);
        Time.timeScale = 1f; 
        Quit();
    }

    private void Quit()
    {
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
