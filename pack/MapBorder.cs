using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FrictionModPack
{
    /// <summary>
    /// Keeps every offline player inside the map. The border is stored as a distance from the centre for each
    /// direction: the arena wall where there is one, otherwise the first mountain crest.
    /// </summary>
    internal class MapBorder : Mod
    {
        private const int Directions = 120;
        private const float MaxRadius = 160f, MinCrest = 8f;
        // How much the border may grow between two neighbouring directions, so that it never has a sharp step.
        private const float MaxStep = 1.12f;

        private static readonly Dictionary<MovementOFFLINE, Vector3> Safe = new Dictionary<MovementOFFLINE, Vector3>();
        private static float[] _radius;
        private static Vector3 _center;
        private static Terrain[] _terrains;
        private static int _scene;

        protected override string Title => "Map border (no escaping)";
        public override bool Gameplay => false;
        protected override bool OnByDefault => true;

        /// <summary>Called after every physics update of every offline player.</summary>
        public void Contain(MovementOFFLINE player)
        {
            int scene = player.gameObject.scene.handle;
            if (_radius == null || _scene != scene) Build(player, scene);
            if (!On.Value) return;

            var body = player.GetComponent<Rigidbody>();
            Vector3 position = body.position;
            if (position.y < Ground(position) - 2.5f)
            {
                Move(player, body, Safe.TryGetValue(player, out var safe) ? safe : _center + Vector3.up);
                body.velocity = Vector3.zero;
                return;
            }

            Vector3 offset = new Vector3(position.x - _center.x, 0f, position.z - _center.z);
            float distance = offset.magnitude;
            Vector3 next = offset + new Vector3(body.velocity.x, 0f, body.velocity.z) * Time.fixedDeltaTime;
            if (distance > 0.1f && next.magnitude > Radius(next))
            {
                Vector3 normal = Normal(offset);
                float outward = Vector3.Dot(body.velocity, normal);
                if (outward > 0f) body.velocity -= normal * outward;
                float limit = Radius(offset);
                if (distance > limit)
                {
                    Vector3 inside = _center + offset / distance * limit;
                    Move(player, body, new Vector3(inside.x, Mathf.Max(position.y, Ground(inside) + 0.5f), inside.z));
                }
            }
            else if (Flight.Grounded(player) && body.detectCollisions) Safe[player] = position;
        }

        private static void Move(MovementOFFLINE player, Rigidbody body, Vector3 position) =>
            body.position = player.transform.position = position;

        private static float Ground(Vector3 position)
        {
            float ground = float.NegativeInfinity;
            foreach (var terrain in _terrains)
                if (terrain != null) ground = Mathf.Max(ground, terrain.SampleHeight(position) + terrain.transform.position.y);
            return ground;
        }

        private static Vector3 Direction(float index)
        {
            float angle = index * 2f * Mathf.PI / Directions;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private static float Index(Vector3 offset) =>
            Mathf.Repeat(Mathf.Atan2(offset.z, offset.x) / (2f * Mathf.PI), 1f) * Directions;

        private static float Radius(Vector3 offset)
        {
            float index = Index(offset);
            int low = Mathf.FloorToInt(index);
            return Mathf.Lerp(_radius[low % Directions], _radius[(low + 1) % Directions], index - low);
        }

        /// <summary>Outward normal of the border, so that players slide along it.</summary>
        private static Vector3 Normal(Vector3 offset)
        {
            float index = Index(offset);
            Vector3 before = Direction(index - 0.5f), after = Direction(index + 0.5f);
            Vector3 along = after * Radius(after) - before * Radius(before);
            return new Vector3(along.z, 0f, -along.x).normalized;
        }

        private static void Build(MovementOFFLINE player, int scene)
        {
            _scene = scene;
            Safe.Clear();
            _terrains = Terrain.activeTerrains;
            _radius = new float[Directions];
            _center = player.transform.position;

            // Arena maps have an invisible oval wall around the start.
            var wall = Object.FindObjectsOfType<MeshCollider>().FirstOrDefault(c => !c.isTrigger && c.bounds.size.y > 25f
                && c.bounds.size.x > 30f && c.bounds.size.x < 60f && c.bounds.size.z > 30f && c.bounds.size.z < 60f
                && !(c.TryGetComponent<Renderer>(out var renderer) && renderer.enabled));
            if (wall != null)
            {
                _center = new Vector3(wall.bounds.center.x, _center.y, wall.bounds.center.z);
                float a = wall.bounds.extents.x - 0.25f, b = wall.bounds.extents.z - 0.25f;
                for (int i = 0; i < Directions; i++)
                {
                    Vector3 d = Direction(i);
                    _radius[i] = a * b / Mathf.Sqrt(b * b * d.x * d.x + a * a * d.z * d.z);
                }
                return;
            }

            for (int i = 0; i < Directions; i++) _radius[i] = Crest(Direction(i));
            // Parts of the map can sit behind a low crest; keep those reachable.
            var needed = new float[Directions];
            foreach (var collider in Object.FindObjectsOfType<Collider>())
            {
                if (collider is TerrainCollider || collider.attachedRigidbody != null || collider.bounds.size.magnitude > 60f) continue;
                Vector3 offset = Vector3.ProjectOnPlane(collider.bounds.center - _center, Vector3.up);
                if (offset.magnitude > 130f) continue;
                int index = Mathf.RoundToInt(Index(offset)) % Directions;
                needed[index] = Mathf.Max(needed[index], offset.magnitude + 12f);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var source = pass == 0 ? needed : _radius;
                var result = new float[Directions];
                for (int i = 0; i < Directions; i++)
                {
                    result[i] = pass == 0 ? _radius[i] : float.MaxValue;
                    for (int j = 0; j < Directions; j++)
                    {
                        int gap = Mathf.Min(Mathf.Abs(i - j), Directions - Mathf.Abs(i - j));
                        float step = Mathf.Pow(MaxStep, gap);
                        result[i] = pass == 0 ? Mathf.Max(result[i], source[j] / step) : Mathf.Min(result[i], source[j] * step);
                    }
                }
                _radius = result;
            }
        }

        /// <summary>Distance to the first mountain top in a direction.</summary>
        private static float Crest(Vector3 direction)
        {
            float top = 0f, at = 0f;
            for (float d = 10f; d < MaxRadius; d++)
            {
                float height = Ground(_center + direction * d);
                if (height > top)
                {
                    top = height;
                    at = d;
                }
                if (top >= MinCrest && height < top - 2f) return at;
            }
            return MaxRadius;
        }
    }
}
