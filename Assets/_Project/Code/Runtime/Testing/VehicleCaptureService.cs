using System.IO;
using BeamMG.Runtime.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Testing
{
    /// <summary>Capture la Game view dans un PNG via RenderTexture (déterministe).</summary>
    public sealed class VehicleCaptureService : MonoBehaviour
    {
        public Camera TargetCamera;
        public int Width = 1280;
        public int Height = 720;

        public string Capture(string filePath, Vector3 center, Vector3 cameraOffset)
        {
            Camera camera = TargetCamera != null ? TargetCamera : Camera.main;
            if (camera == null)
                return null;

            var follow = camera.GetComponent<FollowCamera>();
            if (follow != null)
                follow.enabled = false;

            camera.transform.position = center + cameraOffset;
            camera.transform.LookAt(center + Vector3.up * 0.55f);

            Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? ".");

            var renderTexture = new RenderTexture(Width, Height, 24);
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);

            camera.targetTexture = renderTexture;
            camera.Render();
            RenderTexture.active = renderTexture;
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(filePath, texture.EncodeToPNG());

            RenderTexture.active = null;
            camera.targetTexture = null;
            Destroy(renderTexture);
            Destroy(texture);

            return filePath;
        }
    }
}
