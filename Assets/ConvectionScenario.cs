using System;

namespace EntropyIncluded
{
    // Shared by the playable scene and verification harness: a connected chamber
    // with a heated patch below and a cooled patch high on the opposite wall.
    public static class ConvectionScenario
    {
        public static bool Build(EntropySimulation world, int left, int bottom, int width = 22, int height = 26)
        {
            if (width < 10 || height < 10 || !world.Contains(left, bottom) ||
                !world.Contains(left + width - 1, bottom + height - 1)) return false;
            for (int y = bottom; y < bottom + height; y++) for (int x = left; x < left + width; x++)
            {
                bool wall = x == left || x == left + width - 1 || y == bottom || y == bottom + height - 1;
                bool heater = y == bottom && x >= left + 2 && x <= left + width / 3;
                bool cooler = x == left + width - 1 && y >= bottom + height * 2 / 3 && y < bottom + height - 2;
                CellState c = new CellState(); SimulationDevice device = null;
                double t = heater ? 400 : cooler ? 270 : 300;
                if (wall)
                {
                    c.Solid = heater || cooler ? SolidKind.Aluminium : SolidKind.Rock;
                    c.SolidMass = PhysicsData.Solids[(int)c.Solid].Density * world.CellVolume;
                    if (heater || cooler) device = new SimulationDevice { Kind = DeviceKind.Thermostat, TargetTemperature = t };
                }
                else
                {
                    double p = 101325 * Math.Exp(-0.02885 * world.Gravity * (y - bottom) * world.CellSize / (PhysicsData.R * t));
                    double n = p * world.CellVolume / (PhysicsData.R * t);
                    c.Moles[0] = n * 0.21; c.Moles[2] = n * 0.7896; c.Moles[3] = n * 0.0004;
                }
                c.SetTemperature(t); world.ReplaceCell(x, y, c, device);
            }
            return true;
        }
    }
}
