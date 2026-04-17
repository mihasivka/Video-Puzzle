using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Collider))]
public class PuzzlePiece : MonoBehaviour
{
    private VideoPuzzleBoard board;
    private bool dragging;
    private bool lockedInPlace;
    private Vector3 mouseOffset;
    private Vector3 startSpot;

    public Vector2Int GridIndex { get; private set; }
    public Vector3 CorrectSpot { get; private set; }

    public void Setup(VideoPuzzleBoard boardRef, Vector2Int gridIndex, Vector3 correctSpot, Vector3 startPosition)
    {
        board = boardRef;
        GridIndex = gridIndex;
        CorrectSpot = correctSpot;
        startSpot = startPosition;

        transform.position = startPosition;
        transform.localScale = new Vector3(board.PieceWidth, board.PieceHeight, 1f);
        name = "Piece " + gridIndex.x + "," + gridIndex.y;
    }

    public void SnapIntoPlace()
    {
        dragging = false;
        lockedInPlace = true;
        transform.position = CorrectSpot;
    }

    public bool IsLocked()
    {
        return lockedInPlace;
    }

    public void ResetPiece(Vector3 newStartPosition)
    {
        startSpot = newStartPosition;
        dragging = false;
        lockedInPlace = false;
        transform.position = startSpot;
    }

    private void OnMouseDown()
    {
        if (lockedInPlace)
        {
            return;
        }

        if (board == null || board.IsPuzzleComplete)
        {
            return;
        }

        dragging = true;
        mouseOffset = transform.position - GetMouseWorldPoint();
        transform.position = ForceZZero(transform.position);
    }

    private void OnMouseDrag()
    {
        if (!dragging || board == null)
        {
            return;
        }

        Vector3 newPos = GetMouseWorldPoint() + mouseOffset;
        transform.position = ForceZZero(newPos);
    }

    private void OnMouseUp()
    {
        if (!dragging || board == null)
        {
            return;
        }

        dragging = false;
        transform.position = ForceZZero(transform.position);
        board.TrySnapPiece(this);
    }

    private Vector3 GetMouseWorldPoint()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            return transform.position;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return transform.position;
        }

        // Convert the mouse from screen space to the flat puzzle plane.
        Vector2 mouseScreenPos = mouse.position.ReadValue();
        Vector3 world = cam.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, -cam.transform.position.z));
        return ForceZZero(world);
    }

    private static Vector3 ForceZZero(Vector3 pos)
    {
        pos.z = 0f;
        return pos;
    }
}
