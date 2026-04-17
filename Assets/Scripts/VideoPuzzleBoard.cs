using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using UnityEngine;
using UnityEngine.Video;

public class VideoPuzzleBoard : MonoBehaviour
{
    [Header("Board")]
    [SerializeField] private int gridSize = 4;
    [SerializeField] private float boardWidth = 12f;
    [SerializeField] private float boardAspectRatio = 16f / 9f;
    [SerializeField] private float pieceGap = 0.08f;
    [SerializeField] private float snapDistance = 0.45f;
    [SerializeField] private float traySpacingMultiplier = 0.18f;
    [SerializeField] private float boardOffsetX = 6.2f;

    [Header("Sources")]
    [SerializeField] private string videosFolderName = "PuzzleVideos";
    [SerializeField] private Vector2Int fallbackTextureSize = new Vector2Int(1280, 720);

    private List<PuzzlePiece> pieces = new List<PuzzlePiece>();
    private List<Material> pieceMaterials = new List<Material>();
    private List<VideoEntry> videos = new List<VideoEntry>();
    private HashSet<string> alreadyTriedConvert = new HashSet<string>();

    private Texture currentTexture;
    private RenderTexture currentRenderTexture;
    private Texture2D fallbackTexture;
    private VideoPlayer videoPlayer;
    private GameObject videoObject;
    private Material pieceMaterialTemplate;
    private Material slotMaterialTemplate;

    private bool puzzleFinished;
    private int lockedPieceCount;
    private int selectedVideoIndex = -1;
    private bool autoConverting;
    private bool hideUi;

    private string infoText = "";
    private string errorText = "";
    private string successText = "";

    public bool IsPuzzleComplete
    {
        get { return puzzleFinished; }
    }

    public float PieceWidth
    {
        get { return (boardWidth - ((gridSize - 1) * pieceGap)) / gridSize; }
    }

    public float PieceHeight
    {
        get { return (GetBoardHeight() - ((gridSize - 1) * pieceGap)) / gridSize; }
    }

    private void Start()
    {
        SetupCamera();
        CreateMaterials();
        RefreshVideos();
        CreateBoard();
        LoadStartingVideo();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < pieceMaterials.Count; i++)
        {
            if (pieceMaterials[i] != null)
            {
                Destroy(pieceMaterials[i]);
            }
        }

        if (pieceMaterialTemplate != null)
        {
            Destroy(pieceMaterialTemplate);
        }

        if (slotMaterialTemplate != null)
        {
            Destroy(slotMaterialTemplate);
        }

        ClearLoadedMedia();
    }

    public void TrySnapPiece(PuzzlePiece piece)
    {
        if (piece == null)
        {
            return;
        }

        if (piece.IsLocked())
        {
            return;
        }

        float dist = Vector3.Distance(piece.transform.position, piece.CorrectSpot);
        if (dist > snapDistance)
        {
            return;
        }

        piece.SnapIntoPlace();
        lockedPieceCount++;

        if (lockedPieceCount >= pieces.Count)
        {
            puzzleFinished = true;
            infoText = "Puzzle complete.";
            UnityEngine.Debug.Log("Video puzzle complete.");
        }
    }

    private void ResetPuzzle()
    {
        List<Vector3> newPositions = BuildShuffledStartPositions();

        lockedPieceCount = 0;
        puzzleFinished = false;
        infoText = "Puzzle reset.";

        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i].ResetPiece(newPositions[i]);
        }
    }

    private void ShuffleUnlockedPieces()
    {
        List<PuzzlePiece> unlockedPieces = new List<PuzzlePiece>();

        for (int i = 0; i < pieces.Count; i++)
        {
            if (!pieces[i].IsLocked())
            {
                unlockedPieces.Add(pieces[i]);
            }
        }

        if (unlockedPieces.Count == 0)
        {
            return;
        }

        List<Vector3> newPositions = BuildShuffledStartPositions();
        for (int i = 0; i < unlockedPieces.Count; i++)
        {
            unlockedPieces[i].ResetPiece(newPositions[i]);
        }

        infoText = "Unlocked pieces shuffled.";
    }

    private void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }

        float trayHeight = (gridSize * PieceHeight) + ((gridSize - 1) * GetTrayGap());
        float totalHeight = GetBoardHeight() + PieceHeight + trayHeight + 1.2f;

        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max((totalHeight * 0.5f) + 0.6f, (boardWidth / cam.aspect) * 0.5f + 0.6f);
        cam.transform.position = new Vector3(boardOffsetX, -2.5f, -10f);
        cam.transform.rotation = Quaternion.identity;
        cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);
    }

    private void CreateMaterials()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Unlit/Texture");
        }

        if (shader == null)
        {
            shader = Shader.Find("Unlit/Color");
        }

        pieceMaterialTemplate = new Material(shader);
        slotMaterialTemplate = new Material(shader);

        SetTexture(pieceMaterialTemplate, Texture2D.whiteTexture);
        SetTexture(slotMaterialTemplate, Texture2D.whiteTexture);
        SetColor(slotMaterialTemplate, new Color(0.16f, 0.17f, 0.2f, 1f));
    }

    private void CreateBoard()
    {
        CreateSlots();
        CreatePieces();
    }

    private void CreateSlots()
    {
        GameObject root = new GameObject("Target Slots");
        root.transform.SetParent(transform);

        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                GameObject slot = GameObject.CreatePrimitive(PrimitiveType.Quad);
                slot.name = "Slot " + col + "," + row;
                slot.transform.SetParent(root.transform);
                slot.transform.position = GetBoardPosition(col, row, 0.1f);
                slot.transform.localScale = new Vector3(PieceWidth * 1.05f, PieceHeight * 1.05f, 1f);

                MeshRenderer renderer = slot.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = slotMaterialTemplate;

                Collider slotCollider = slot.GetComponent<Collider>();
                if (slotCollider != null)
                {
                    Destroy(slotCollider);
                }
            }
        }
    }

    private void CreatePieces()
    {
        GameObject root = new GameObject("Puzzle Pieces");
        root.transform.SetParent(transform);

        List<Vector3> startPositions = BuildShuffledStartPositions();
        int startIndex = 0;

        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                GameObject pieceObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                pieceObject.transform.SetParent(root.transform);

                MeshRenderer pieceRenderer = pieceObject.GetComponent<MeshRenderer>();
                Material pieceMaterial = new Material(pieceMaterialTemplate);
                SetupPieceMaterial(pieceMaterial, col, row);
                pieceRenderer.sharedMaterial = pieceMaterial;
                pieceMaterials.Add(pieceMaterial);

                PuzzlePiece piece = pieceObject.AddComponent<PuzzlePiece>();
                Vector3 correctSpot = GetBoardPosition(col, row, 0f);
                piece.Setup(this, new Vector2Int(col, row), correctSpot, startPositions[startIndex]);

                pieces.Add(piece);
                startIndex++;
            }
        }
    }

    private void RefreshVideos()
    {
        videos.Clear();

        string folder = GetVideosFolderPath();
        Directory.CreateDirectory(folder);

        string[] files = Directory.GetFiles(folder);
        for (int i = 0; i < files.Length; i++)
        {
            string extension = Path.GetExtension(files[i]).ToLowerInvariant();
            if (extension == ".mp4")
            {
                videos.Add(new VideoEntry(files[i], extension));
            }
        }

        videos.Sort(delegate (VideoEntry a, VideoEntry b)
        {
            return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });
    }

    private void LoadStartingVideo()
    {
        if (videos.Count == 0)
        {
            LoadFallbackTexture("No videos found. Add .mp4 files to " + GetVideosFolderPath() + ".");
            return;
        }

        SelectVideo(0);
    }

    private void SelectVideo(int index)
    {
        if (index < 0 || index >= videos.Count)
        {
            return;
        }

        selectedVideoIndex = index;
        errorText = "";
        successText = "";

        VideoEntry video = videos[index];
        if (video.Extension == ".mp4")
        {
            LoadMp4(video);
        }
        else
        {
            LoadFallbackTexture("Unsupported file type: " + video.Extension);
        }
    }

    private void LoadMp4(VideoEntry video)
    {
        ClearLoadedMedia();
        errorText = "";

        videoObject = new GameObject("Video Playback");
        videoObject.transform.SetParent(transform);

        videoPlayer = videoObject.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = true;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
        videoPlayer.skipOnDrop = true;
        videoPlayer.waitForFirstFrame = true;
        videoPlayer.source = VideoSource.Url;
        videoPlayer.url = new Uri(video.Path).AbsoluteUri;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.prepareCompleted += OnVideoPrepared;
        videoPlayer.errorReceived += OnVideoError;
        videoPlayer.Prepare();

        infoText = "Preparing MP4: " + video.DisplayName;
    }

    private void OnVideoPrepared(VideoPlayer preparedPlayer)
    {
        if (preparedPlayer == null)
        {
            return;
        }

        if (currentRenderTexture != null)
        {
            currentRenderTexture.Release();
            Destroy(currentRenderTexture);
        }

        int width = (int)Mathf.Max(2, preparedPlayer.width);
        int height = (int)Mathf.Max(2, preparedPlayer.height);

        currentRenderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        currentRenderTexture.name = "VideoPuzzleRenderTexture";
        currentRenderTexture.Create();

        preparedPlayer.targetTexture = currentRenderTexture;
        preparedPlayer.Play();

        currentTexture = currentRenderTexture;
        UpdatePieceTextures();

        errorText = "";
        successText = "Loaded successfully: " + Path.GetFileName(preparedPlayer.url);
        infoText = "Playing MP4: " + Path.GetFileName(preparedPlayer.url) + " (" + width + "x" + height + ")";
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        string fileName = Path.GetFileName(source.url);
        successText = "";

        if (!autoConverting && TryStartAutoConvert(source.url))
        {
            errorText = "";
            infoText = "Video failed to load. Trying automatic conversion for " + fileName + "...";
            LoadFallbackTexture("Video failed to load. Trying automatic conversion for " + fileName + "...");
            return;
        }

        errorText = "Failed to load " + fileName + ". Unity's Windows video backend rejected this file.";
        LoadFallbackTexture("Could not play " + fileName + ". Automatic conversion failed or is unavailable.");
    }

    private bool TryStartAutoConvert(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        Uri sourceUri;
        bool gotUri = Uri.TryCreate(url, UriKind.Absolute, out sourceUri);
        if (!gotUri || !sourceUri.IsFile)
        {
            return false;
        }

        string inputPath = sourceUri.LocalPath;
        if (!File.Exists(inputPath))
        {
            return false;
        }

        if (!string.Equals(Path.GetExtension(inputPath), ".mp4", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (alreadyTriedConvert.Contains(inputPath))
        {
            return false;
        }

        alreadyTriedConvert.Add(inputPath);
        StartCoroutine(AutoConvertAndReload(inputPath));
        return true;
    }

    // Try to fix videos Unity does not like by running the helper script.
    private IEnumerator AutoConvertAndReload(string inputPath)
    {
        autoConverting = true;
        errorText = "";
        successText = "";

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string scriptPath = Path.Combine(projectRoot, "Tools", "Convert-VideoForUnity.ps1");
        string outputPath = Path.Combine(
            Path.GetDirectoryName(inputPath),
            Path.GetFileNameWithoutExtension(inputPath) + "_unity_auto.mp4");

        if (!File.Exists(scriptPath))
        {
            autoConverting = false;
            errorText = "Automatic conversion helper was not found.";
            LoadFallbackTexture("Automatic conversion helper was not found.");
            yield break;
        }

        Process process;
        try
        {
            process = new Process();
            process.StartInfo = new ProcessStartInfo();
            process.StartInfo.FileName = "powershell";
            process.StartInfo.Arguments = "-ExecutionPolicy Bypass -File \"" + scriptPath + "\" -InputFile \"" + inputPath + "\" -OutputFile \"" + outputPath + "\"";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.WorkingDirectory = projectRoot;
            process.Start();
        }
        catch (Exception e)
        {
            autoConverting = false;
            errorText = "Automatic conversion could not start. Make sure PowerShell and ffmpeg are available.";
            LoadFallbackTexture("Automatic conversion could not start. " + e.Message);
            yield break;
        }

        while (!process.HasExited)
        {
            infoText = "Converting " + Path.GetFileName(inputPath) + " to a Unity-friendly MP4...";
            yield return null;
        }

        string stdOut = process.StandardOutput.ReadToEnd();
        string stdErr = process.StandardError.ReadToEnd();
        int exitCode = process.ExitCode;
        process.Dispose();

        autoConverting = false;

        if (exitCode != 0 || !File.Exists(outputPath))
        {
            errorText = "Automatic conversion failed for " + Path.GetFileName(inputPath) + ".";
            LoadFallbackTexture("Automatic conversion failed. " + GetFirstUsefulLine(stdErr, stdOut, "Check that ffmpeg is installed and the source file is readable."));
            yield break;
        }

        RefreshVideos();
        successText = "Auto-converted successfully: " + Path.GetFileName(outputPath);
        infoText = "Conversion complete. Loading " + Path.GetFileName(outputPath) + "...";

        for (int i = 0; i < videos.Count; i++)
        {
            if (string.Equals(videos[i].Path, outputPath, StringComparison.OrdinalIgnoreCase))
            {
                SelectVideo(i);
                yield break;
            }
        }

        errorText = "Converted file was created but not found in the source list: " + Path.GetFileName(outputPath) + ".";
        LoadFallbackTexture("Converted file was created but could not be selected automatically.");
    }

    private void LoadFallbackTexture(string message)
    {
        ClearLoadedMedia();

        fallbackTexture = CreateFallbackTexture();
        currentTexture = fallbackTexture;
        UpdatePieceTextures();
        infoText = message;
    }

    private void ClearLoadedMedia()
    {
        if (videoPlayer != null)
        {
            videoPlayer.prepareCompleted -= OnVideoPrepared;
            videoPlayer.errorReceived -= OnVideoError;
        }

        if (videoObject != null)
        {
            Destroy(videoObject);
            videoObject = null;
        }

        videoPlayer = null;
        currentTexture = null;

        if (currentRenderTexture != null)
        {
            currentRenderTexture.Release();
            Destroy(currentRenderTexture);
            currentRenderTexture = null;
        }

        if (fallbackTexture != null)
        {
            Destroy(fallbackTexture);
            fallbackTexture = null;
        }
    }

    // Simple placeholder image so the puzzle still works if the video fails to load.
    private Texture2D CreateFallbackTexture()
    {
        int width = Mathf.Max(128, fallbackTextureSize.x);
        int height = Mathf.Max(128, fallbackTextureSize.y);

        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.name = "PuzzleFallbackTexture";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color[] colors = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                float v = y / (float)(height - 1);

                Color horizontal = Color.Lerp(new Color(0.95f, 0.45f, 0.23f), new Color(0.18f, 0.72f, 0.95f), u);
                Color vertical = Color.Lerp(new Color(0.92f, 0.9f, 0.3f), new Color(0.2f, 0.2f, 0.5f), v);
                Color mixed = Color.Lerp(horizontal, vertical, 0.5f);

                float lineX = Mathf.Abs((u * gridSize) - Mathf.Round(u * gridSize));
                float lineY = Mathf.Abs((v * gridSize) - Mathf.Round(v * gridSize));
                float lineMask = (lineX < 0.02f || lineY < 0.02f) ? 0.3f : 0f;

                colors[(y * width) + x] = Color.Lerp(mixed, Color.black, lineMask);
            }
        }

        texture.SetPixels(colors);
        texture.Apply();
        return texture;
    }

    private List<Vector3> BuildShuffledStartPositions()
    {
        List<Vector3> positions = new List<Vector3>();
        float trayTop = -((GetBoardHeight() * 0.5f) + PieceHeight + (GetTrayGap() * 0.75f));

        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                float x = boardOffsetX + ((col - ((gridSize - 1) * 0.5f)) * (PieceWidth + GetTrayGap()));
                float y = trayTop - (row * (PieceHeight + GetTrayGap()));
                positions.Add(new Vector3(x, y, 0f));
            }
        }

        for (int i = 0; i < positions.Count; i++)
        {
            int other = UnityEngine.Random.Range(i, positions.Count);
            Vector3 temp = positions[i];
            positions[i] = positions[other];
            positions[other] = temp;
        }

        return positions;
    }

    private Vector3 GetBoardPosition(int col, int row, float z)
    {
        float strideX = PieceWidth + pieceGap;
        float strideY = PieceHeight + pieceGap;
        float startX = -((gridSize - 1) * strideX * 0.5f);
        float startY = ((gridSize - 1) * strideY * 0.5f);

        return new Vector3(boardOffsetX + startX + (col * strideX), startY - (row * strideY), z);
    }

    private void SetupPieceMaterial(Material material, int col, int row)
    {
        // All pieces use the same video texture.
        // The scale and offset decide which part of the video each piece shows.
        Vector2 scale = new Vector2(1f / gridSize, 1f / gridSize);
        Vector2 offset = new Vector2(col / (float)gridSize, 1f - ((row + 1f) / gridSize));

        SetTexture(material, currentTexture == null ? Texture2D.whiteTexture : currentTexture);
        SetTextureScale(material, scale);
        SetTextureOffset(material, offset);
    }

    private void UpdatePieceTextures()
    {
        Texture textureToUse = currentTexture == null ? Texture2D.whiteTexture : currentTexture;

        SetTexture(pieceMaterialTemplate, textureToUse);

        for (int i = 0; i < pieceMaterials.Count; i++)
        {
            if (pieceMaterials[i] != null)
            {
                SetTexture(pieceMaterials[i], textureToUse);
            }
        }
    }

    private float GetBoardHeight()
    {
        return boardWidth / boardAspectRatio;
    }

    private float GetTrayGap()
    {
        return PieceHeight * traySpacingMultiplier;
    }

    private string GetVideosFolderPath()
    {
        return Path.Combine(Application.streamingAssetsPath, videosFolderName);
    }

    private static void SetTexture(Material material, Texture texture)
    {
        material.mainTexture = texture;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", texture);
        }
    }

    private static void SetColor(Material material, Color color)
    {
        material.color = color;

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }
    }

    private static void SetTextureScale(Material material, Vector2 scale)
    {
        material.mainTextureScale = scale;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureScale("_BaseMap", scale);
        }
    }

    private static void SetTextureOffset(Material material, Vector2 offset)
    {
        material.mainTextureOffset = offset;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureOffset("_BaseMap", offset);
        }
    }

    private static string GetFirstUsefulLine(params string[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(values[i]))
            {
                continue;
            }

            using (StringReader reader = new StringReader(values[i]))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        return line.Trim();
                    }
                }
            }
        }

        return "";
    }

    private void OnGUI()
    {
        string toggleLabel = hideUi ? "Show UI" : "Hide UI";
        if (GUI.Button(new Rect(16f, 16f, 100f, 30f), toggleLabel))
        {
            hideUi = !hideUi;
        }

        if (hideUi)
        {
            return;
        }

        float panelWidth = 460f;
        float screenHeight = Screen.height;
        float sidePadding = 16f;
        float buttonWidth = 130f;
        float buttonHeight = 32f;
        float buttonGap = 12f;
        float bottomButtonsTop = screenHeight - 56f;

        GUI.Box(new Rect(16f, 16f, panelWidth, 140f), "");
        GUI.Label(new Rect(28f, 26f, panelWidth - 24f, 22f), "Drag pieces into the 4x4 grid. The board uses a fixed 16:9 source area.");
        GUI.Label(new Rect(28f, 48f, panelWidth - 24f, 22f), infoText);
        GUI.Label(new Rect(28f, 70f, panelWidth - 24f, 22f), "Folder: " + GetVideosFolderPath());
        GUI.Label(new Rect(28f, 92f, panelWidth - 24f, 22f), "Supported scan types: .mp4");

        if (puzzleFinished)
        {
            GUI.Label(new Rect(28f, 114f, panelWidth - 24f, 22f), "All 16 pieces are in place.");
        }

        float messageTop = 164f;

        if (successText != "")
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(0.18f, 0.5f, 0.24f, 0.96f);
            GUI.Box(new Rect(16f, messageTop, panelWidth, 78f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(28f, messageTop + 12f, panelWidth - 24f, 22f), "Video Loaded");
            GUI.Label(new Rect(28f, messageTop + 34f, panelWidth - 24f, 40f), successText);
            GUI.color = oldColor;
            messageTop += 90f;
        }

        if (errorText != "")
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(0.75f, 0.18f, 0.18f, 0.96f);
            GUI.Box(new Rect(16f, messageTop, panelWidth, 78f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(28f, messageTop + 12f, panelWidth - 24f, 22f), "Video Load Failed");
            GUI.Label(new Rect(28f, messageTop + 34f, panelWidth - 24f, 40f), errorText);
            GUI.color = oldColor;
            messageTop += 90f;
        }

        float extraButtonRows = puzzleFinished ? 1f : 0f;
        float bottomReserved = buttonHeight + 24f + (extraButtonRows * (buttonHeight + 12f));
        float listHeight = Mathf.Max(68f, bottomButtonsTop - messageTop - bottomReserved);
        float listTop = messageTop;

        GUI.Box(new Rect(16f, listTop, panelWidth, listHeight), "");
        GUI.Label(new Rect(28f, listTop + 10f, panelWidth - 24f, 22f), "Choose source:");

        if (videos.Count == 0)
        {
            GUI.Label(new Rect(28f, listTop + 34f, panelWidth - 24f, 22f), "No files detected yet.");
            return;
        }

        for (int i = 0; i < videos.Count; i++)
        {
            float buttonY = listTop + 34f + (i * 34f);
            if (buttonY + 28f > listTop + listHeight - 8f)
            {
                break;
            }

            string buttonLabel = videos[i].DisplayName;
            if (i == selectedVideoIndex)
            {
                buttonLabel = "> " + buttonLabel;
            }

            if (GUI.Button(new Rect(28f, buttonY, panelWidth - 24f, 28f), buttonLabel))
            {
                SelectVideo(i);
            }
        }

        if (GUI.Button(new Rect(sidePadding, bottomButtonsTop, buttonWidth, buttonHeight), "Refresh Folder"))
        {
            RefreshVideos();
            if (videos.Count == 0)
            {
                LoadFallbackTexture("No videos found. Add .mp4 files to " + GetVideosFolderPath() + ".");
            }
            else
            {
                SelectVideo(Mathf.Clamp(selectedVideoIndex, 0, videos.Count - 1));
            }
        }

        if (GUI.Button(new Rect(sidePadding + buttonWidth + buttonGap, bottomButtonsTop, buttonWidth, buttonHeight), "Shuffle Pieces"))
        {
            ShuffleUnlockedPieces();
        }

        if (puzzleFinished)
        {
            if (GUI.Button(new Rect(sidePadding, bottomButtonsTop - (buttonHeight + 12f), buttonWidth, buttonHeight), "Reset Puzzle"))
            {
                ResetPuzzle();
            }
        }
    }

    private struct VideoEntry
    {
        public string Path;
        public string Extension;
        public string DisplayName;

        public VideoEntry(string path, string extension)
        {
            Path = path;
            Extension = extension;
            DisplayName = System.IO.Path.GetFileName(path);
        }
    }
}
