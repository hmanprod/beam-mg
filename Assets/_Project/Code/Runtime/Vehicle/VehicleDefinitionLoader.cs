using System.IO;
using BeamMG.Simulation.Vehicle;
using UnityEngine;

namespace BeamMG.Runtime.Vehicle
{
    /// <summary>Charge une définition de véhicule JSON depuis StreamingAssets.</summary>
    public static class VehicleDefinitionLoader
    {
        public static VehicleDefinition LoadFromStreamingAssets(string relativePath)
        {
            string path = Path.Combine(Application.streamingAssetsPath, relativePath);
            if (!File.Exists(path))
                return null;

            try
            {
                string json = File.ReadAllText(path);
                return JsonUtility.FromJson<VehicleDefinition>(json);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"Définition véhicule illisible ({path}) : {exception.Message}");
                return null;
            }
        }
    }
}
