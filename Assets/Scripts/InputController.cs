using UnityEngine;
using UnityEngine.EventSystems;

// Aims the ACTIVE catapult (CatapultManager.ActiveCatapult). Reads touch OR mouse
// through one pointer path; ignores presses that land on uGUI (arrows, carousel).
public class InputController : MonoBehaviour
{
    public CatapultManager catapultManager;   // wired in the Inspector (Phase 5)

    public float touchSensitivityMinY = 1f;
    public float touchSensitivityMaxY = 4f;

    public float touchSensitivityX = 50;

    private float _touchSensitivityY = 1;

    private Vector2 _startPos;
    private bool _dragging;
    private Catapult _dragCatapult;

    private void Update()
    {
        Catapult active = catapultManager ? catapultManager.ActiveCatapult : null;
        if (!active)
        {
            _dragging = false;
            return;
        }

        // A switch mid-drag drops the drag: the new active catapult must not inherit
        // the old drag's rotation deltas.
        if (_dragging && _dragCatapult != active)
        {
            _dragging = false;
        }

        if (!TryGetPointer(out Vector2 position, out bool pressedThisFrame, out bool releasedThisFrame))
        {
            return;
        }

        // Ignore presses that land on a UI element (the arrows, the carousel, ...).
        // Legacy Input and uGUI never talk to each other — uGUI "consuming" a click
        // does NOT stop Input.GetMouseButton from reporting it. We must ask ourselves.
        if (pressedThisFrame && EventSystem.current && IsPointerOverUI())
        {
            return;
        }

        if (pressedThisFrame)
        {
            _startPos = position;
            _dragging = true;
            _dragCatapult = active;
            return;
        }

        if (releasedThisFrame)
        {
            if (_dragging)
            {
                _dragging = false;
                Launch(active.launcher);
            }
            return;
        }

        if (_dragging)
        {
            Aim(position);
        }
    }

    // One pointer path: touch wins when a finger is down, otherwise the mouse.
    private static bool TryGetPointer(out Vector2 position, out bool pressedThisFrame, out bool releasedThisFrame)
    {
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            position = touch.position;
            pressedThisFrame = touch.phase == TouchPhase.Began;
            releasedThisFrame = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
            return true;
        }

        position = Input.mousePosition;
        pressedThisFrame = Input.GetMouseButtonDown(0);
        releasedThisFrame = Input.GetMouseButtonUp(0);
        bool held = Input.GetMouseButton(0);
        return held || releasedThisFrame;
    }

    private static bool IsPointerOverUI()
    {
        return Input.touchCount > 0
            ? EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId)
            : EventSystem.current.IsPointerOverGameObject();
    }

    private void Aim(Vector2 position)
    {
        ProjectileLuncher launcher = catapultManager.ActiveCatapult.launcher;
        if (!launcher) return;

        float windowWidth = Screen.width;
        float windowHeight = Screen.height;

        Vector2 dragPos = position - _startPos;

        // Sensitivity maths kept exactly as it was — only the pointer source changed.
        dragPos.x = (dragPos.x / windowWidth) * touchSensitivityX;
        _touchSensitivityY = Mathf.Lerp(touchSensitivityMaxY, touchSensitivityMinY, dragPos.y / windowHeight);
        dragPos.y = Mathf.Clamp(((dragPos.y / windowHeight) * _touchSensitivityY * 60) + 60, 0, 60);

        launcher.RotateCatapultHead(dragPos.y);
        launcher.RotateCatapultBody(dragPos.x);
    }

    private static void Launch(ProjectileLuncher launcher)
    {
        if (launcher) launcher.ShootAndResetCatapultHeadRotation();
    }
}
