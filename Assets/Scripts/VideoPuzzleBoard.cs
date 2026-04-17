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
    private List<Material> mats = new List<Material>();
    private List<VideoEntry> vids = new List<VideoEntry>();
    // List of videos that arent compatible and have been tested for conversion
    private HashSet<string> attemptedConversions = new HashSet<string>();

    private Texture tex;
    private RenderTexture vidTex;
    private Texture2D backupTex;
    private VideoPlayer vp;
    private GameObject vidObj;
    private Material pieceMaterialTemp;
    private Material slotMaterialTemp;

    private bool finished;
    private int lockedCount;
    private int chosenVid = -1;
    private bool autoConvertVideo;
    private bool hideUi;

    private string infoTxt = "";
    private string errorTxt = "";
    private string successTxt = "";

    public bool IsPuzzleComplete
    {
        get { return finished; }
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
        LoadVideoList();
        SetupBoard();
        LoadFirstVideo();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < mats.Count; i++)
        {
            if (mats[i] != null)
            {
                Destroy(mats[i]);
            }
        }

        if (pieceMaterialTemp != null)
        {
            Destroy(pieceMaterialTemp);
        }

        if (slotMaterialTemp != null)
        {
            Destroy(slotMaterialTemp);
        }

        ClearVideoData();
    }
// Snapping logic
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
        lockedCount++;

        if (lockedCount >= pieces.Count)
        {
            finished = true;
            infoTxt = "Puzzle complete.";
            UnityEngine.Debug.Log("Video puzzle complete.");
        }
    }

// Reseting logic
    private void ResetPuzzle()
    {
        List<Vector3> newPositions = ShuffleStartPositions();

        lockedCount = 0;
        finished = false;
        infoTxt = "Puzzle reset.";

        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i].ResetPiece(newPositions[i]);
        }
    }

// Shuffling logic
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

        List<Vector3> newPositions = ShuffleStartPositions();
        for (int i = 0; i < unlockedPieces.Count; i++)
        {
            unlockedPieces[i].ResetPiece(newPositions[i]);
        }

        infoTxt = "Unlocked pieces shuffled.";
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

        pieceMaterialTemp = new Material(shader);
        slotMaterialTemp = new Material(shader);

        PutTexture(pieceMaterialTemp, Texture2D.whiteTexture);
        PutTexture(slotMaterialTemp, Texture2D.whiteTexture);
        slotMaterialTemp.color = new Color(0.16f, 0.17f, 0.2f, 1f);
        if (slotMaterialTemp.HasProperty("_BaseColor"))
        {
            slotMaterialTemp.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.2f, 1f));
        }
    }

    private void SetupBoard()
    {
        SetupSlots();
        MakePieces();
    }

    private void SetupSlots()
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
                slot.transform.position = GetBoardPositions(col, row, 0.1f);
                slot.transform.localScale = new Vector3(PieceWidth * 1.05f, PieceHeight * 1.05f, 1f);

                MeshRenderer renderer = slot.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = slotMaterialTemp;

                Collider slotCollider = slot.GetComponent<Collider>();
                if (slotCollider != null)
                {
                    Destroy(slotCollider);
                }
            }
        }
    }

// Makes pieces according to the grid size
    private void MakePieces()
    {
        GameObject root = new GameObject("Puzzle Pieces");
        root.transform.SetParent(transform);

        List<Vector3> startPositions = ShuffleStartPositions();
        int startIndex = 0;

        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                GameObject pieceObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                pieceObject.transform.SetParent(root.transform);

                MeshRenderer pieceRenderer = pieceObject.GetComponent<MeshRenderer>();
                Material pieceMaterial = new Material(pieceMaterialTemp);
                SetupPieces(pieceMaterial, col, row);
                pieceRenderer.sharedMaterial = pieceMaterial;
                mats.Add(pieceMaterial);

                PuzzlePiece piece = pieceObject.AddComponent<PuzzlePiece>();
                Vector3 correctSpot = GetBoardPositions(col, row, 0f);
                piece.Setup(this, new Vector2Int(col, row), correctSpot, startPositions[startIndex]);

                pieces.Add(piece);
                startIndex++;
            }
        }
    }

    private void LoadVideoList()
    {
        vids.Clear();

        string folder = GetVideoPath();
        Directory.CreateDirectory(folder);

        string[] files = Directory.GetFiles(folder);
        for (int i = 0; i < files.Length; i++)
        {
            string extension = Path.GetExtension(files[i]).ToLowerInvariant();
            if (extension == ".mp4")
            {
                vids.Add(new VideoEntry(files[i], extension));
            }
        }

        vids.Sort(delegate (VideoEntry a, VideoEntry b)
        {
            return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });
    }

    private void LoadFirstVideo()
    {
        if (vids.Count == 0)
        {
            LoadFallbackTexture("No videos found. Add .mp4 files to " + GetVideoPath() + ".");
            return;
        }

        SetVideo(0);
    }

    private void SetVideo(int index)
    {
        if (index < 0 || index >= vids.Count)
        {
            return;
        }

        chosenVid = index;
        errorTxt = "";
        successTxt = "";

        VideoEntry video = vids[index];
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
        ClearVideoData();
        errorTxt = "";

        vidObj = new GameObject("Video Playback");
        vidObj.transform.SetParent(transform);

        vp = vidObj.AddComponent<VideoPlayer>();
        vp.playOnAwake = false;
        vp.isLooping = true;
        vp.audioOutputMode = VideoAudioOutputMode.None;
        vp.skipOnDrop = true;
        vp.waitForFirstFrame = true;
        vp.source = VideoSource.Url;
        vp.url = new Uri(video.Path).AbsoluteUri;
        vp.renderMode = VideoRenderMode.RenderTexture;
        vp.prepareCompleted += OnVideoPrepared;
        vp.errorReceived += OnVideoError;
        vp.Prepare();

        infoTxt = "Preparing MP4: " + video.DisplayName;
    }

// If the video loads successfully set the textures
    private void OnVideoPrepared(VideoPlayer preparedPlayer)
    {
        if (preparedPlayer == null)
        {
            return;
        }

        if (vidTex != null)
        {
            vidTex.Release();
            Destroy(vidTex);
        }

        int width = (int)Mathf.Max(2, preparedPlayer.width);
        int height = (int)Mathf.Max(2, preparedPlayer.height);

        vidTex = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        vidTex.name = "VideoPuzzleRenderTexture";
        vidTex.Create();

        preparedPlayer.targetTexture = vidTex;
        preparedPlayer.Play();

        tex = vidTex;
        UpdatePieceTextures();

        errorTxt = "";
        successTxt = "Loaded successfully: " + Path.GetFileName(preparedPlayer.url);
        infoTxt = "Playing MP4: " + Path.GetFileName(preparedPlayer.url) + " (" + width + "x" + height + ")";
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        string fileName = Path.GetFileName(source.url);
        successTxt = "";

        if (!autoConvertVideo && TryAutoConvert(source.url))
        {
            errorTxt = "";
            infoTxt = "Video failed to load. Trying automatic conversion for " + fileName + "...";
            LoadFallbackTexture("Video failed to load. Trying automatic conversion for " + fileName + "...");
            return;
        }

        errorTxt = "Failed to load " + fileName + ". Unity's Windows video backend rejected this file.";
        LoadFallbackTexture("Could not play " + fileName + ". Automatic conversion failed or is unavailable.");
    }

// Try to fix videos Unity cant run using ffmpeg (requires ffmpeg installed on windows)
    private bool TryAutoConvert(string url)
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

        if (attemptedConversions.Contains(inputPath))
        {
            return false;
        }

        attemptedConversions.Add(inputPath);
        StartCoroutine(ConvertAndReload(inputPath));
        return true;
    }

    
    private IEnumerator ConvertAndReload(string inputPath)
    {
        autoConvertVideo = true;
        errorTxt = "";
        successTxt = "";

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string scriptPath = Path.Combine(projectRoot, "Tools", "Convert-VideoForUnity.ps1");
        string outputPath = Path.Combine(
            Path.GetDirectoryName(inputPath),
            Path.GetFileNameWithoutExtension(inputPath) + "_unity_auto.mp4");

        if (!File.Exists(scriptPath))
        {
            autoConvertVideo = false;
            errorTxt = "Automatic conversion helper was not found.";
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
            autoConvertVideo = false;
            errorTxt = "Automatic conversion could not start. Make sure PowerShell and ffmpeg are available.";
            LoadFallbackTexture("Automatic conversion could not start. " + e.Message);
            yield break;
        }

        while (!process.HasExited)
        {
            infoTxt = "Converting " + Path.GetFileName(inputPath) + " to a Unity-friendly MP4...";
            yield return null;
        }

        int exitCode = process.ExitCode;
        process.Dispose();

        autoConvertVideo = false;

        if (exitCode != 0 || !File.Exists(outputPath))
        {
            errorTxt = "Automatic conversion failed for " + Path.GetFileName(inputPath) + ".";
            LoadFallbackTexture("Automatic conversion failed. Check if ffmpeg is installed.");
            yield break;
        }

        LoadVideoList();
        successTxt = "Auto-converted successfully: " + Path.GetFileName(outputPath);
        infoTxt = "Conversion complete. Loading " + Path.GetFileName(outputPath) + "...";

        for (int i = 0; i < vids.Count; i++)
        {
            if (string.Equals(vids[i].Path, outputPath, StringComparison.OrdinalIgnoreCase))
            {
                SetVideo(i);
                yield break;
            }
        }

        errorTxt = "Converted file was created but not found in the source list: " + Path.GetFileName(outputPath) + ".";
        LoadFallbackTexture("Converted file was created but could not be selected automatically.");
    }

    private void LoadFallbackTexture(string message)
    {
        ClearVideoData();

        backupTex = CreateFallbackImg();
        tex = backupTex;
        UpdatePieceTextures();
        infoTxt = message;
    }

    private void ClearVideoData()
    {
        if (vp != null)
        {
            vp.prepareCompleted -= OnVideoPrepared;
            vp.errorReceived -= OnVideoError;
        }

        if (vidObj != null)
        {
            Destroy(vidObj);
            vidObj = null;
        }

        vp = null;
        tex = null;

        if (vidTex != null)
        {
            vidTex.Release();
            Destroy(vidTex);
            vidTex = null;
        }

        if (backupTex != null)
        {
            Destroy(backupTex);
            backupTex = null;
        }
    }

    // Simple placeholder image so the puzzle still works if the video fails to load.
    private Texture2D CreateFallbackImg()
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

    private List<Vector3> ShuffleStartPositions()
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

    private Vector3 GetBoardPositions(int col, int row, float z)
    {
        float strideX = PieceWidth + pieceGap;
        float strideY = PieceHeight + pieceGap;
        float startX = -((gridSize - 1) * strideX * 0.5f);
        float startY = ((gridSize - 1) * strideY * 0.5f);

        return new Vector3(boardOffsetX + startX + (col * strideX), startY - (row * strideY), z);
    }

    private void SetupPieces(Material material, int col, int row)
    {
        // This is the main trick.
        // All pieces use the same video, but each one looks at a different part of it.
        Vector2 scale = new Vector2(1f / gridSize, 1f / gridSize);
        Vector2 offset = new Vector2(col / (float)gridSize, 1f - ((row + 1f) / gridSize));

        PutTexture(material, tex == null ? Texture2D.whiteTexture : tex);
        material.mainTextureScale = scale;
        material.mainTextureOffset = offset;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureScale("_BaseMap", scale);
            material.SetTextureOffset("_BaseMap", offset);
        }
    }

    private void UpdatePieceTextures()
    {
        Texture textureToUse = tex == null ? Texture2D.whiteTexture : tex;

        PutTexture(pieceMaterialTemp, textureToUse);

        for (int i = 0; i < mats.Count; i++)
        {
            if (mats[i] != null)
            {
                PutTexture(mats[i], textureToUse);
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

    private string GetVideoPath()
    {
        return Path.Combine(Application.streamingAssetsPath, videosFolderName);
    }

    private static void PutTexture(Material material, Texture texture)
    {
        material.mainTexture = texture;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", texture);
        }
    }

// Simple Gui for video selection and info display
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
        
        float bottomButtonsTop = screenHeight - 56f;

        GUI.Box(new Rect(16f, 16f, panelWidth, 140f), "");
        GUI.Label(new Rect(28f, 26f, panelWidth - 24f, 22f), "Drag pieces into the 4x4 grid. The board uses a fixed 16:9 source area.");
        GUI.Label(new Rect(28f, 48f, panelWidth - 24f, 22f), infoTxt);
        GUI.Label(new Rect(28f, 70f, panelWidth - 24f, 22f), "Folder: " + GetVideoPath());
        GUI.Label(new Rect(28f, 92f, panelWidth - 24f, 22f), "Supported scan types: .mp4");

        if (finished)
        {
            GUI.Label(new Rect(28f, 114f, panelWidth - 24f, 22f), "All 16 pieces are in place.");
        }

        float messageTop = 164f;

        if (successTxt != "")
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(0.18f, 0.5f, 0.24f, 0.96f);
            GUI.Box(new Rect(16f, messageTop, panelWidth, 78f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(28f, messageTop + 12f, panelWidth - 24f, 22f), "Video Loaded");
            GUI.Label(new Rect(28f, messageTop + 34f, panelWidth - 24f, 40f), successTxt);
            GUI.color = oldColor;
            messageTop += 90f;
        }

        if (errorTxt != "")
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(0.75f, 0.18f, 0.18f, 0.96f);
            GUI.Box(new Rect(16f, messageTop, panelWidth, 78f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(28f, messageTop + 12f, panelWidth - 24f, 22f), "Video Load Failed");
            GUI.Label(new Rect(28f, messageTop + 34f, panelWidth - 24f, 40f), errorTxt);
            GUI.color = oldColor;
            messageTop += 90f;
        }

        float extraButtonRows = finished ? 1f : 0f;
        float bottomReserved = buttonHeight + 24f + (extraButtonRows * (buttonHeight + 12f));
        float listHeight = Mathf.Max(68f, bottomButtonsTop - messageTop - bottomReserved);
        float listTop = messageTop;

        GUI.Box(new Rect(16f, listTop, panelWidth, listHeight), "");
        GUI.Label(new Rect(28f, listTop + 10f, panelWidth - 24f, 22f), "Choose source:");

        if (vids.Count == 0)
        {
            GUI.Label(new Rect(28f, listTop + 34f, panelWidth - 24f, 22f), "No files detected yet.");
            return;
        }

        for (int i = 0; i < vids.Count; i++)
        {
            float buttonY = listTop + 34f + (i * 34f);
            if (buttonY + 28f > listTop + listHeight - 8f)
            {
                break;
            }

            string buttonLabel = vids[i].DisplayName;
            if (i == chosenVid)
            {
                buttonLabel = "> " + buttonLabel;
            }

            if (GUI.Button(new Rect(28f, buttonY, panelWidth - 24f, 28f), buttonLabel))
            {
                SetVideo(i);
            }
        }

        if (GUI.Button(new Rect(sidePadding, bottomButtonsTop, buttonWidth, buttonHeight), "Shuffle Pieces"))
        {
            ShuffleUnlockedPieces();
        }

        if (finished)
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
