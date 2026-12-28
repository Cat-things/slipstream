using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace FrictionModPack
{
    internal class DoubleJump : Mod
    {
        private ConfigEntry<float> _extra;
        private int _used;
        protected override string Title => "Double jump";
        protected override void Options(ConfigFile c) => _extra = Option(c, "Extra", "Extra jumps", 1, 1, 5);

        public override void Tick()
        {
            if (Flight.Grounded(Player))
            {
                _used = 0;
                return;
            }
            if (Flight.Coyote(Player) > 0f || Flight.Mantling(Player) || _used >= Mathf.RoundToInt(_extra.Value)
                || WallJump.JumpedThisFrame || !Keys.Down(KeyCode.Space)) return;
            _used++;
            Body.velocity = new Vector3(Body.velocity.x, Player.jumpHeight, Body.velocity.z);
            Player.LocalSound(6);
        }
    }

    internal class WallJump : Mod
    {
        private static int _frame = -1;
        private ConfigEntry<float> _push;
        public static bool JumpedThisFrame => _frame == Time.frameCount;
        protected override string Title => "Wall jump";
        protected override void Options(ConfigFile c) => _push = Option(c, "Push", "Push", 9, 3, 25);

        public override void Tick()
        {
            if (Flight.Grounded(Player) || Flight.Coyote(Player) > 0f || !FindWall(out var normal)
                || !Keys.Down(KeyCode.Space)) return;
            _frame = Time.frameCount;
            Body.velocity = normal * _push.Value + Vector3.up * Player.jumpHeight;
            Flight.Launch(0.35f);
            Player.LocalSound(6);
        }

        private bool FindWall(out Vector3 normal)
        {
            float reach = Player.isMineCollider.bounds.extents.x + 0.25f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 direction = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                if (Physics.Raycast(Player.transform.position, direction, out var hit, reach, Player.groundLayer,
                        QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.3f)
                {
                    normal = new Vector3(hit.normal.x, 0, hit.normal.z).normalized;
                    return true;
                }
            }
            normal = default;
            return false;
        }
    }

    internal class Fly : Mod
    {
        private ConfigEntry<float> _speed;
        private ConfigEntry<KeyCode> _key;
        private bool _flying;
        protected override string Title => "Fly (noclip)";
        public override bool OwnsPhysics => _flying;

        protected override void Options(ConfigFile c)
        {
            _key = Key(c, "", KeyCode.V);
            _speed = Option(c, "Speed", "Speed", 20, 5, 80);
        }

        public override void Tick()
        {
            if (Keys.Down(_key.Value)) SetFlying(!_flying);
            if (_flying) Flight.LastMantle(Player) = Time.time;
        }

        public override void FixedTick()
        {
            if (!_flying) return;
            // The game's own axes cover arrow keys and WASD.
            Vector3 move = Camera.forward * Input.GetAxisRaw(Player.axisY) + Camera.right * Input.GetAxisRaw(Player.axisX)
                + Vector3.up * ((Keys.Held(KeyCode.Space) ? 1 : 0) - (Keys.Held(KeyCode.LeftShift) ? 1 : 0));
            Body.velocity = Vector3.ClampMagnitude(move, 1f) * _speed.Value;
        }

        private void SetFlying(bool on)
        {
            _flying = on;
            if (Player == null) return;
            Body.useGravity = !on;
            Body.detectCollisions = !on;
        }

        protected override void Exit()
        {
            if (_flying) SetFlying(false);
        }
    }

    internal class Grapple : Mod
    {
        private ConfigEntry<float> _speed;
        private ConfigEntry<KeyCode> _key;
        private Vector3 _anchor;
        private LineRenderer _rope;
        protected override string Title => "Grappling hook (hold)";
        public override bool OwnsPhysics => _rope != null;

        protected override void Options(ConfigFile c)
        {
            _key = Key(c, "", KeyCode.E);
            _speed = Option(c, "Speed", "Pull speed", 28, 10, 60);
        }

        public override void Tick()
        {
            bool held = Keys.Held(_key.Value);
            if (held && _rope == null && FindAnchor()) _rope = Visuals.Line("ModPack Rope", 0.08f, new Color(1f, 0.6f, 0.1f));
            if (!held && _rope != null)
            {
                Release();
                Flight.Launch(1.2f);
            }
            if (_rope == null) return;
            Flight.LastMantle(Player) = Time.time;
            _rope.SetPosition(0, Player.transform.position);
            _rope.SetPosition(1, _anchor);
        }

        private bool FindAnchor()
        {
            // Start past the player so scenery between them and the camera is not grabbed.
            float skip = Vector3.Distance(Camera.position, Player.transform.position);
            Vector3 from = Camera.position + Camera.forward * skip;
            if (!Physics.Raycast(from, Camera.forward, out var hit, 90f, Player.groundLayer, QueryTriggerInteraction.Ignore)) return false;
            _anchor = hit.point;
            return true;
        }

        public override void FixedTick()
        {
            if (_rope == null) return;
            Vector3 to = _anchor - Body.position;
            Vector3 target = to.magnitude < 1.5f ? Vector3.zero : to.normalized * _speed.Value;
            Body.velocity = Vector3.Lerp(Body.velocity, target, 10f * Time.fixedDeltaTime);
        }

        private void Release()
        {
            if (_rope != null) Object.Destroy(_rope.gameObject);
            _rope = null;
        }

        protected override void Exit() => Release();
    }

    internal class SlowMotion : Mod
    {
        private ConfigEntry<float> _scale;
        private ConfigEntry<KeyCode> _key;
        private bool _slow;
        protected override string Title => "Slow motion (hold)";

        protected override void Options(ConfigFile c)
        {
            _key = Key(c, "", KeyCode.Q);
            _scale = Option(c, "Scale", "Time scale", 0.3f, 0.05f, 0.9f);
        }

        public override void Tick()
        {
            if (Keys.Held(_key.Value))
            {
                _slow = true;
                Time.timeScale = _scale.Value;
            }
            else Exit();
        }

        protected override void Exit()
        {
            if (_slow) Time.timeScale = 1f;
            _slow = false;
        }
    }

    internal class Rewind : Mod
    {
        private const float Seconds = 10f;
        private readonly List<(Vector3 Position, Vector3 Velocity)> _history = new List<(Vector3, Vector3)>();
        private ConfigEntry<KeyCode> _key;
        private bool _rewinding;
        protected override string Title => "Rewind (hold)";
        public override bool OwnsPhysics => _rewinding;
        protected override void Options(ConfigFile c) => _key = Key(c, "", KeyCode.R);
        protected override void Enter() => _history.Clear();

        public override void Tick()
        {
            _rewinding = Keys.Held(_key.Value);
            if (_rewinding) Flight.LastMantle(Player) = Time.time;
        }

        public override void FixedTick()
        {
            if (!_rewinding)
            {
                if (_history.Count >= Seconds / Time.fixedDeltaTime) _history.RemoveAt(0);
                _history.Add((Body.position, Body.velocity));
                return;
            }
            if (_history.Count == 0)
            {
                Body.velocity = Vector3.zero;
                return;
            }
            int index = Mathf.Max(0, _history.Count - 2);
            Body.position = _history[index].Position;
            Body.velocity = _history[index].Velocity;
            _history.RemoveRange(index, _history.Count - index);
        }

        protected override void Exit() => _rewinding = false;
    }

    internal class Checkpoints : Mod
    {
        private ConfigEntry<KeyCode> _save, _load;
        private Vector3? _point;
        protected override string Title => "Checkpoints (save / load)";

        protected override void Options(ConfigFile c)
        {
            _save = Key(c, "Save", KeyCode.F5);
            _load = Key(c, "Load", KeyCode.F6);
        }

        protected override void Enter() => _point = null;

        public override void Tick()
        {
            if (Keys.Down(_save.Value)) _point = Player.transform.position;
            if (Keys.Down(_load.Value) && _point.HasValue) Teleport(_point.Value);
        }
    }

    internal class Bouncy : Mod
    {
        private ConfigEntry<float> _bounce;
        protected override string Title => "Bouncy landings (crouch to stop)";
        protected override void Options(ConfigFile c) => _bounce = Option(c, "Amount", "Bounce", 0.8f, 0.2f, 1.2f);

        public override void Collided(Collision collision)
        {
            float impact = Mathf.Abs(collision.relativeVelocity.y);
            if (impact < 6f || collision.contactCount == 0 || collision.GetContact(0).normal.y < 0.6f
                || Input.GetButton(Player.playerID + "Crouch")) return;
            Body.velocity = new Vector3(Body.velocity.x, Mathf.Min(impact * _bounce.Value, 40f), Body.velocity.z);
        }
    }

    internal class Size : Mod
    {
        private ConfigEntry<float> _scale;
        private Vector3 _stockScale, _stockBox;
        protected override string Title => "Giant / tiny player";
        protected override void Options(ConfigFile c) => _scale = Option(c, "Scale", "Size", 2f, 0.3f, 6f);

        protected override void Enter()
        {
            _stockScale = Player.transform.localScale;
            _stockBox = Player.boxSize;
        }

        public override void Tick() => Resize(_scale.Value);

        private void Resize(float scale)
        {
            Vector3 target = _stockScale * scale;
            float growth = target.y - Player.transform.localScale.y;
            if (growth == 0f) return;
            // Grow from the feet, not into the floor.
            if (growth > 0f) Player.transform.position += Vector3.up * growth * 0.5f;
            Player.transform.localScale = target;
            Player.boxSize = _stockBox * scale;
        }

        protected override void Exit()
        {
            if (Player == null) return;
            Player.transform.localScale = _stockScale;
            Player.boxSize = _stockBox;
        }
    }
}
