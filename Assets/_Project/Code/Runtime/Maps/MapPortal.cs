using UnityEngine;

namespace BeamMG.Runtime.Maps
{
    /// <summary>
    /// Portail d'accès à une autre map : deux piliers et un linteau colorés
    /// (primitives sans collider PhysX) matérialisent une « porte » que l'on
    /// franchit en roulant. Le véhicule étant un soft-body custom (sans Rigidbody),
    /// les triggers PhysX ne le voient pas : le déclenchement est un test de
    /// proximité XZ du centre du véhicule, effectué par <see cref="MapHub"/>.
    /// </summary>
    public sealed class MapPortal : MonoBehaviour
    {
        public string Label = "Pamela";
        public float Width = 8f;
        public float Height = 4.5f;
        public float Depth = 2.5f;
        public Color Color = new Color(0.2f, 0.8f, 1f);

        /// <summary>Le point (centre du véhicule) est-il dans l'emprise du portail ?</summary>
        public bool Contains(Vector3 point)
        {
            Vector3 delta = point - transform.position;
            // Repère local : rotation Y inverse (même convention que SurfaceZone).
            float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
            float cos = Mathf.Cos(yaw);
            float sin = Mathf.Sin(yaw);
            float localX = delta.x * cos - delta.z * sin;
            float localZ = delta.x * sin + delta.z * cos;
            return Mathf.Abs(localX) <= Width * 0.5f && Mathf.Abs(localZ) <= Depth;
        }

        /// <summary>Construit le portail (piliers + linteau) sous un nouveau GameObject racine.</summary>
        public static MapPortal Create(
            string name,
            string label,
            Vector3 position,
            float yawDeg,
            float width,
            Color color,
            Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            var portal = go.AddComponent<MapPortal>();
            portal.Label = label;
            portal.Width = width;
            portal.Color = color;

            float height = portal.Height;
            const float post = 0.45f;
            Material material = CreateMaterial(color);

            CreatePart(go.transform, "PostLeft",
                new Vector3(-width * 0.5f, height * 0.5f, 0f), new Vector3(post, height, post), material);
            CreatePart(go.transform, "PostRight",
                new Vector3(width * 0.5f, height * 0.5f, 0f), new Vector3(post, height, post), material);
            CreatePart(go.transform, "Beam",
                new Vector3(0f, height + post * 0.5f, 0f), new Vector3(width + post, post, post), material);
            return portal;
        }

        private static void CreatePart(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        private static Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            return material;
        }
    }
}
