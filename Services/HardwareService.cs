
using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace FpsMonitor.Services
{
    public class HardwareSnapshot
    {
        public float? CpuLoad { get; set; }
        public float? CpuTemperature { get; set; }

        public float? GpuLoad { get; set; }
        public float? GpuTemperature { get; set; }

        public float? VramUsed { get; set; }
    }

    public class HardwareService : IDisposable
    {
        private readonly Computer computer;

        public HardwareService()
        {
            computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true
            };

            computer.Open();
        }

        public HardwareSnapshot Read()
        {
            var result = new HardwareSnapshot();

            foreach (IHardware hardware in computer.Hardware)
            {
                UpdateRecursive(hardware);

                var sensors = GetSensorsRecursive(hardware).ToList();

                if (hardware.HardwareType == HardwareType.Cpu)
                {
                    result.CpuLoad = FindSensor(
                        sensors,
                        SensorType.Load,
                        "CPU Total",
                        "Total");

                    result.CpuTemperature = FindCpuTemperature(sensors);
                }

                bool isGpu =
                    hardware.HardwareType == HardwareType.GpuNvidia ||
                    hardware.HardwareType == HardwareType.GpuAmd ||
                    hardware.HardwareType == HardwareType.GpuIntel;

                if (isGpu)
                {
                    result.GpuLoad = FindSensor(
                        sensors,
                        SensorType.Load,
                        "GPU Core");

                    result.GpuTemperature = FindSensor(
                        sensors,
                        SensorType.Temperature,
                        "GPU Core");

                    var memorySensor = sensors.FirstOrDefault(s =>
                        s.Value.HasValue &&
                        s.SensorType == SensorType.SmallData &&
                        (
                            s.Name.Equals(
                                "GPU Memory Used",
                                StringComparison.OrdinalIgnoreCase)

                            || s.Name.Equals(
                                "D3D Dedicated Memory Used",
                                StringComparison.OrdinalIgnoreCase)

                            || s.Name.Equals(
                                "Memory Used",
                                StringComparison.OrdinalIgnoreCase)
                        ));

                    if (memorySensor != null)
                    {
                        result.VramUsed =
                            memorySensor.Value.Value / 1024f;
                    }
                }
            }

            return result;
        }

        private static float? FindCpuTemperature(
            IEnumerable<ISensor> sensors)
        {
            var temperatures = sensors
                .Where(s =>
                    s.SensorType == SensorType.Temperature &&
                    s.Value.HasValue &&
                    s.Value.Value > 0 &&
                    s.Value.Value < 110)
                .ToList();

            if (temperatures.Count == 0)
                return null;

            // Приоритетные датчики AMD Ryzen.
            string[] preferredNames =
            {
                "CPU (Tctl/Tdie)",
                "Core (Tctl/Tdie)",
                "CPU Die",
                "Tdie",
                "Tctl",
                "CPU Package",
                "CPU CCD1 (Tdie)",
                "CCD1 (Tdie)",
                "Core Max",
                "Package"
            };

            foreach (string name in preferredNames)
            {
                var sensor = temperatures.FirstOrDefault(s =>
                    s.Name.Contains(
                        name,
                        StringComparison.OrdinalIgnoreCase));

                if (sensor != null)
                    return sensor.Value;
            }

            // Если названий выше нет, выбираем доступный
            // температурный датчик процессора.
            return temperatures
                .OrderByDescending(s =>
                    s.Name.Contains(
                        "CPU",
                        StringComparison.OrdinalIgnoreCase))
                .First()
                .Value;
        }

        private static float? FindSensor(
            IEnumerable<ISensor> sensors,
            SensorType type,
            params string[] preferredNames)
        {
            var matching = sensors
                .Where(s =>
                    s.SensorType == type &&
                    s.Value.HasValue)
                .ToList();

            foreach (string name in preferredNames)
            {
                var preferred = matching.FirstOrDefault(s =>
                    s.Name.Contains(
                        name,
                        StringComparison.OrdinalIgnoreCase));

                if (preferred != null)
                    return preferred.Value;
            }

            return matching.FirstOrDefault()?.Value;
        }

        private static void UpdateRecursive(IHardware hardware)
        {
            hardware.Update();

            foreach (IHardware child in hardware.SubHardware)
            {
                UpdateRecursive(child);
            }
        }

        private static IEnumerable<ISensor> GetSensorsRecursive(
            IHardware hardware)
        {
            foreach (ISensor sensor in hardware.Sensors)
            {
                yield return sensor;
            }

            foreach (IHardware child in hardware.SubHardware)
            {
                foreach (ISensor sensor in GetSensorsRecursive(child))
                {
                    yield return sensor;
                }
            }
        }

        public void Dispose()
        {
            computer.Close();
        }
    }
}
