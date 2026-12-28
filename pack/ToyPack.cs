using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace FrictionModPack
{
    internal class BallGun : Mod
    {
        private const int MaxBalls = 60;
        private readonly Queue<GameObject> _balls = new Queue<GameObject>();
        private ConfigEntry<KeyCode> _key;
        private ConfigEntry<float> _size, _speed;
        private PhysicMaterial _rubber;
        protected override string Title => "Bouncy ball gun";

        protected override void Options(ConfigFile c)
        {
            _key = Key(c, "", KeyCode.B);
            _size = Option(c, "Size", "Ball size", 0.6f, 0.2f, 4f);
            _speed = Option(c, "Speed", "Ball speed", 22, 5, 60);
        }

        public override void Tick()
        {
            if (!Keys.Down(_key.Value)) return;
            if (_rubber == null)
                _rubber = new PhysicMaterial("ModPack Rubber") { bounciness = 0.9f, bounceCombine = PhysicMaterialCombine.Maximum };
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "ModPack Ball";
            ball.transform.localScale = Vector3.one * _size.Value;
            ball.transform.position = Player.transform.position + Camera.forward * (0.8f + _size.Value) + Vector3.up * (0.3f + _size.Value * 0.5f);
            ball.GetComponent<Collider>().sharedMaterial = _rubber;
            ball.GetComponent<Renderer>().material.color = Color.HSVToRGB(Random.value, 0.8f, 1f);
            var body = ball.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.velocity = Camera.forward * _speed.Value + Vector3.up * 3f;
            _balls.Enqueue(ball);
            if (_balls.Count > MaxBalls) Remove(_balls.Dequeue());
        }

        private static void Remove(GameObject ball)
        {
            if (ball == null) return;
            Object.Destroy(ball.GetComponent<Renderer>().material);
            Object.Destroy(ball);
        }

        protected override void Exit()
        {
            while (_balls.Count > 0) Remove(_balls.Dequeue());
        }
    }

    internal class Blast : Mod
    {
        private const float Radius = 12f;
        private ConfigEntry<KeyCode> _key;
        private ConfigEntry<float> _power;
        private float _ready;
        protected override string Title => "Shockwave";

        protected override void Options(ConfigFile c)
        {
            _key = Key(c, "", KeyCode.F);
            _power = Option(c, "Power", "Power", 18, 5, 60);
        }

        public override void Tick()
        {
            if (!Keys.Down(_key.Value) || Time.time < _ready) return;
            _ready = Time.time + 0.4f;
            Vector3 center = Player.transform.position;
            foreach (var body in Physics.OverlapSphere(center, Radius).Select(c => c.attachedRigidbody).Distinct())
                if (body != null && body != Body && !body.isKinematic)
                    body.AddExplosionForce(_power.Value, center, Radius, 0.6f, ForceMode.VelocityChange);
            Body.velocity = new Vector3(Body.velocity.x, _power.Value * 0.6f, Body.velocity.z);
            Flight.Launch(0.4f);
            Plugin.Run(Ring(center));
        }

        private static IEnumerator Ring(Vector3 center)
        {
            const int points = 48;
            var ring = Visuals.Line("ModPack Shockwave", 0.35f, Color.white);
            ring.loop = true;
            ring.positionCount = points;
            for (float t = 0f; t < 1f && ring != null; t += Time.deltaTime / 0.45f)
            {
                float radius = Mathf.Lerp(0.5f, Radius, Mathf.Sqrt(t));
                for (int i = 0; i < points; i++)
                    ring.SetPosition(i, center + Quaternion.Euler(0, i * 360f / points, 0) * Vector3.forward * radius);
                ring.startColor = ring.endColor = new Color(0.4f, 0.9f, 1f, 1f - t);
                yield return null;
            }
            if (ring != null) Object.Destroy(ring.gameObject);
        }
    }

    internal class Rainbow : Mod
    {
        private ConfigEntry<float> _speed;
        private Color _stock;
        protected override string Title => "Rainbow player";
        public override bool Gameplay => false;
        protected override void Options(ConfigFile c) => _speed = Option(c, "Speed", "Speed", 0.5f, 0.1f, 3f);
        protected override void Enter() => _stock = Player.sr.color;
        public override void Tick() => Player.sr.color = Visuals.Hue(_speed.Value);

        protected override void Exit()
        {
            if (Player != null) Player.sr.color = _stock;
        }
    }

    internal class Trail : Mod
    {
        private ConfigEntry<float> _length;
        private TrailRenderer _trail;
        protected override string Title => "Rainbow trail";
        public override bool Gameplay => false;
        protected override void Options(ConfigFile c) => _length = Option(c, "Length", "Length (s)", 0.7f, 0.2f, 4f);

        protected override void Enter()
        {
            var holder = new GameObject("ModPack Trail");
            holder.transform.SetParent(Player.transform, false);
            _trail = holder.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = Visuals.LineMaterial;
            _trail.startWidth = 0.55f;
            _trail.endWidth = 0f;
            _trail.minVertexDistance = 0.1f;
        }

        public override void Tick()
        {
            _trail.time = _length.Value;
            Color color = Visuals.Hue(0.5f);
            _trail.startColor = color;
            _trail.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        protected override void Exit()
        {
            if (_trail != null) Object.Destroy(_trail.gameObject);
        }
    }

    internal class Speedometer : Mod
    {
        public static float Top;
        private float _speed;
        private GUIStyle _style;
        protected override string Title => "Speedometer";
        public override bool Gameplay => false;
        protected override void Enter() => Top = _speed = 0f;

        public override void Tick()
        {
            _speed = new Vector2(Body.velocity.x, Body.velocity.z).magnitude;
            Top = Mathf.Max(Top, _speed);
        }

        public override void Hud()
        {
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, richText = true };
            _style.fontSize = Screen.height / 30;
            var area = new Rect(0, Screen.height * 0.8f, Screen.width, Screen.height * 0.16f);
            string text = _speed.ToString("0.0") + " m/s\n<size=" + Screen.height / 55 + ">top " + Top.ToString("0.0") + "</size>";
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(area.x + 2, area.y + 2, area.width, area.height), text, _style);
            _style.normal.textColor = Color.white;
            GUI.Label(area, text, _style);
        }
    }

    internal class Disco : Mod
    {
        private ConfigEntry<float> _speed;
        private (Light Light, Color Color)[] _lights = new (Light, Color)[0];
        private Color _ambient;
        protected override string Title => "Disco lights";
        public override bool Gameplay => false;
        // Kept slow on purpose: smooth colour changes, no strobing.
        protected override void Options(ConfigFile c) => _speed = Option(c, "Speed", "Speed", 0.2f, 0.05f, 0.6f);

        protected override void Enter()
        {
            _ambient = RenderSettings.ambientLight;
            _lights = Object.FindObjectsOfType<Light>().Where(l => l.type == LightType.Directional)
                .Select(l => (l, l.color)).ToArray();
        }

        public override void Tick()
        {
            Color color = Visuals.Hue(_speed.Value);
            foreach (var l in _lights)
                if (l.Light != null) l.Light.color = color;
            RenderSettings.ambientLight = Color.Lerp(_ambient, color, 0.5f);
        }

        protected override void Exit()
        {
            bool sameScene = false;
            foreach (var l in _lights)
            {
                if (l.Light == null) continue;
                l.Light.color = l.Color;
                sameScene = true;
            }
            if (sameScene) RenderSettings.ambientLight = _ambient;
        }
    }
}
