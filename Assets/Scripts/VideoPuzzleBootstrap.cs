using UnityEngine;

public static class VideoPuzzleBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void MakeBoardIfNeeded()
    {
        // This lets the sample scene stay empty and still boot the puzzle.
        if (Object.FindAnyObjectByType<VideoPuzzleBoard>() != null)
        {
            return;
        }

        GameObject obj = new GameObject("Video Puzzle Board");
        obj.AddComponent<VideoPuzzleBoard>();
    }
}
