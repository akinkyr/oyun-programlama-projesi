using UnityEngine;
using BombTag.Sim;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.Game
{
    /// <summary>
    /// Samples WASD/Arrow movement, mouse-cursor ground aim, and Q/E/R (or 1/2/3) ability triggers.
    /// Queues ability presses across Update frames so FixedUpdate never drops a tap.
    /// </summary>
    public sealed class HumanInput
    {
        Vector2 move;
        Vector2 aim;
        int queuedAbility = -1;

        public void SampleUpdate(SimCharacter actor)
        {
            move = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;

                if (kb.qKey.wasPressedThisFrame || kb.digit1Key.wasPressedThisFrame) queuedAbility = 0;
                else if (kb.eKey.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame) queuedAbility = 1;
                else if (kb.rKey.wasPressedThisFrame || kb.digit3Key.wasPressedThisFrame) queuedAbility = 2;
            }

            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse != null && cam != null && actor != null)
            {
                var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                var plane = new Plane(Vector3.up, Vector3.zero);
                if (plane.Raycast(ray, out float dist))
                {
                    Vector3 hit = ray.GetPoint(dist);
                    Vector2 dir = new Vector2(hit.x - actor.Position.x, hit.z - actor.Position.y);
                    if (dir.sqrMagnitude > 0.04f) aim = dir.normalized;
                }
            }
#endif
            if (move.sqrMagnitude > 1f) move.Normalize();
            if (aim.sqrMagnitude < 0.01f && move.sqrMagnitude > 0.01f) aim = move.normalized;
        }

        public SimInput ConsumeForFixedStep()
        {
            var input = new SimInput
            {
                Move = move,
                Aim = aim,
                Ability = queuedAbility
            };
            queuedAbility = -1;
            return input;
        }

        public void Reset()
        {
            move = Vector2.zero;
            aim = Vector2.zero;
            queuedAbility = -1;
        }
    }
}
