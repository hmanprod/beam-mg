using System;

namespace BeamMG.Simulation.Vehicle
{
    /// <summary>
    /// Catégories de pièces d'un véhicule, déduites de l'identifiant de pièce
    /// (convention JBeam/DAE : kajzercolt_door_L, kajzercolt_hood, ...).
    /// Module C# pur, partagé par le convertisseur, le skinner et les tests.
    /// </summary>
    public static class VehiclePartCatalog
    {
        private static readonly (string Prefix, string Category)[] Rules =
        {
            ("doorpanel", "DoorPanel"),
            ("doorglass", "Glass"),
            ("door", "Door"),
            ("hood", "Hood"),
            ("tailgate", "Tailgate"),
            ("bumper", "Bumper"),
            ("fender", "Fender"),
            ("mudflap", "Mudflap"),
            ("quarterglass", "Glass"),
            ("windshield", "Glass"),
            ("glass", "Glass"),
            ("headlight", "Light"),
            ("taillight", "Light"),
            ("foglight", "Light"),
            ("signal", "Light"),
            ("chmsl", "Light"),
            ("light", "Light"),
            ("mirror", "Mirror"),
            ("exhaust", "Exhaust"),
            ("engine", "Powertrain"),
            ("transmission", "Powertrain"),
            ("differential", "Powertrain"),
            ("halfshaft", "Powertrain"),
            ("flywheel", "Powertrain"),
            ("intake", "Powertrain"),
            ("oilpan", "Powertrain"),
            ("radiator", "Powertrain"),
            ("brake", "Brake"),
            ("hubcap", "Wheel"),
            ("hub", "WheelHub"),
            ("wheel", "Wheel"),
            ("tire", "Wheel"),
            ("tyre", "Wheel"),
            ("seat", "Interior"),
            ("dash", "Interior"),
            ("steer", "Interior"),
            ("shifter", "Interior"),
            ("gauge", "Interior"),
            ("interior", "Interior"),
            ("intpanel", "Interior"),
            ("parcelshelf", "Interior"),
            ("sunvisor", "Interior"),
            ("suspension", "Suspension"),
            ("strut", "Suspension"),
            ("swaybar", "Suspension"),
            ("fueltank", "FuelTank"),
            ("body", "Body"),
            ("tubs", "Body"),
            ("quarters", "Body"),
            ("sideskirt", "Body"),
            ("sidetrim", "Body"),
            ("grille", "Body"),
            ("spoiler", "Body"),
            ("wing", "Body"),
            ("badge", "Body"),
            ("lettering", "Body"),
            ("licenseplate", "Body"),
        };

        public static string CategoryFor(string partId)
        {
            if (string.IsNullOrEmpty(partId))
                return "Other";

            string low = partId.ToLowerInvariant();
            for (int i = 0; i < Rules.Length; i++)
            {
                if (low.Contains(Rules[i].Prefix, StringComparison.Ordinal))
                    return Rules[i].Category;
            }

            return "Other";
        }
    }
}
