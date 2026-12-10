using UnityEditor;

/// <summary>
/// "Ask about tips at the next New Game" (unity/TUTORIAL_PLAN.md, A): in the Editor the owner always has saves, so the
/// first-run question would never show. The flag lives in SessionState, which survives the domain reload of entering Play
/// Mode; the game takes it up at the next New Game (Tips.TakeEditorAsk) and keeps that answer in memory only.
/// </summary>
public static class TipsMenu
{
    [MenuItem("Tidefinder/Ask about tips at the next New Game")]
    private static void AskNextNewGame()
    {
        SessionState.SetBool(Tips.EDITOR_ASK, true);
        UnityEngine.Debug.Log("The next New Game asks about tips (this answer is not saved).");
    }
}
