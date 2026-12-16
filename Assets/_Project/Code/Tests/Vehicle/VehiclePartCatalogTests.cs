using BeamMG.Simulation.Vehicle;
using NUnit.Framework;

namespace BeamMG.Tests.Vehicle
{
    public sealed class VehiclePartCatalogTests
    {
        [Test]
        public void CategoryFor_MapsKnownPartIds()
        {
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_door_L"), Is.EqualTo("Door"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_doorpanel_R"), Is.EqualTo("DoorPanel"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_doorglass_L"), Is.EqualTo("Glass"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_windshield"), Is.EqualTo("Glass"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_hood"), Is.EqualTo("Hood"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_tailgate"), Is.EqualTo("Tailgate"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_bumper_F_a"), Is.EqualTo("Bumper"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_fender_L_a"), Is.EqualTo("Fender"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_headlight_L"), Is.EqualTo("Light"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_taillight_R"), Is.EqualTo("Light"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_mirror_L_a"), Is.EqualTo("Mirror"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_exhaust"), Is.EqualTo("Exhaust"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_transmission_5M"), Is.EqualTo("Powertrain"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_brake_F"), Is.EqualTo("Brake"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_seat_FL_a"), Is.EqualTo("Interior"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_swaybar_F"), Is.EqualTo("Suspension"));
            Assert.That(VehiclePartCatalog.CategoryFor("kajzercolt_body"), Is.EqualTo("Body"));
            Assert.That(VehiclePartCatalog.CategoryFor("inconnu_xyz"), Is.EqualTo("Other"));
            Assert.That(VehiclePartCatalog.CategoryFor(null), Is.EqualTo("Other"));
            Assert.That(VehiclePartCatalog.CategoryFor(""), Is.EqualTo("Other"));
        }
    }
}
