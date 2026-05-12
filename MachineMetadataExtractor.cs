using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class MachineMetadata
    {
        public string MachineId { get; set; }
        public string ProcessorId { get; set; }
        public string MotherboardSerial { get; set; }
        public string MacAddress { get; set; }
        public string OsVersion { get; set; }
        public string ComputerName { get; set; }
        public string UserName { get; set; }
        public string DomainName { get; set; }
        public string SystemUuid { get; set; }
        public string BiosSerial { get; set; }
        public string CpuSignature { get; set; }
        public string MemorySignature { get; set; }
        public string DiskSignature { get; set; }
        public string NetworkSignature { get; set; }
        public string HardwareHash { get; set; }
        public string SoftwareHash { get; set; }
        public string CombinedMachineFingerprint { get; set; }
        public DateTime GeneratedAt { get; set; }
        public Dictionary<string, object> AdditionalMetadata { get; set; }
    }

    public class MachineMetadataExtractor
    {
        private static MachineMetadata _cachedMetadata;
        private static readonly object _cacheLock = new object();

        public async Task<MachineMetadata> ExtractMachineMetadata()
        {
            var metadata = new MachineMetadata
            {
                GeneratedAt = DateTime.UtcNow,
                AdditionalMetadata = new Dictionary<string, object>()
            };

            // Extract real hardware information - NO FALLBACKS
            await ExtractRealHardwareInfo(metadata);
            await ExtractRealSoftwareInfo(metadata);
            await ExtractRealNetworkInfo(metadata);
            await ExtractRealGPUInfo(metadata);
            await GenerateRealSignaturesAndHashes(metadata);
            metadata.CombinedMachineFingerprint = GenerateCombinedFingerprint(metadata);

            Console.WriteLine("✅ Real machine metadata extracted successfully");
            return metadata;
        }

        private async Task ExtractRealHardwareInfo(MachineMetadata metadata)
        {
            // Processor information - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Processor"))
            {
                foreach (ManagementObject obj in searcher.Get())
                {
                    metadata.ProcessorId = obj["ProcessorId"]?.ToString() ?? throw new InvalidOperationException("Processor ID not found");
                    metadata.CpuSignature = GenerateCpuSignature(obj);
                    break;
                }
            }

            // Motherboard information - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_BaseBoard"))
            {
                foreach (ManagementObject obj in searcher.Get())
                {
                    metadata.MotherboardSerial = obj["SerialNumber"]?.ToString() ?? throw new InvalidOperationException("Motherboard serial not found");
                    break;
                }
            }

            // BIOS information - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_BIOS"))
            {
                foreach (ManagementObject obj in searcher.Get())
                {
                    metadata.BiosSerial = obj["SerialNumber"]?.ToString() ?? throw new InvalidOperationException("BIOS serial not found");
                    metadata.SystemUuid = obj["SMBIOSBIOSUUID"]?.ToString() ?? throw new InvalidOperationException("System UUID not found");
                    break;
                }
            }

            // Memory information - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
            {
                var memoryInfo = new List<string>();
                foreach (ManagementObject obj in searcher.Get())
                {
                    var capacity = Convert.ToInt64(obj["Capacity"]);
                    var speed = obj["Speed"]?.ToString() ?? throw new InvalidOperationException("Memory speed not found");
                    var manufacturer = obj["Manufacturer"]?.ToString() ?? throw new InvalidOperationException("Memory manufacturer not found");
                    memoryInfo.Add($"{capacity}_{speed}_{manufacturer}");
                }
                if (memoryInfo.Count == 0) throw new InvalidOperationException("No physical memory found");
                metadata.MemorySignature = string.Join("|", memoryInfo);
            }

            // Disk information - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalDisk"))
            {
                var diskInfo = new List<string>();
                foreach (ManagementObject obj in searcher.Get())
                {
                    var model = obj["Model"]?.ToString() ?? throw new InvalidOperationException("Disk model not found");
                    var serial = obj["SerialNumber"]?.ToString() ?? throw new InvalidOperationException("Disk serial not found");
                    var size = Convert.ToInt64(obj["Size"]);
                    diskInfo.Add($"{model}_{serial}_{size}");
                }
                if (diskInfo.Count == 0) throw new InvalidOperationException("No physical disks found");
                metadata.DiskSignature = string.Join("|", diskInfo);
            }

            Console.WriteLine("✅ Real hardware information extracted");
        }

        private async Task ExtractRealSoftwareInfo(MachineMetadata metadata)
        {
            // OS information - REAL SYSTEM ONLY
            metadata.OsVersion = Environment.OSVersion.ToString();
            metadata.ComputerName = Environment.MachineName;
            metadata.UserName = Environment.UserName;
            metadata.DomainName = Environment.UserDomainName;

            // .NET version - REAL SYSTEM ONLY
            var dotNetVersion = Environment.Version.ToString();
            metadata.AdditionalMetadata["dotnet_version"] = dotNetVersion;

            // Process information - REAL SYSTEM ONLY
            var process = Process.GetCurrentProcess();
            metadata.AdditionalMetadata["process_id"] = process.Id;
            metadata.AdditionalMetadata["process_start_time"] = process.StartTime;
            metadata.AdditionalMetadata["working_set"] = process.WorkingSet64;

            // System information - REAL SYSTEM ONLY
            metadata.AdditionalMetadata["system_directory"] = Environment.SystemDirectory;
            metadata.AdditionalMetadata["processor_count"] = Environment.ProcessorCount;
            metadata.AdditionalMetadata["system_page_size"] = Environment.SystemPageSize;

            Console.WriteLine("✅ Real software information extracted");
        }

        private async Task ExtractRealNetworkInfo(MachineMetadata metadata)
        {
            // MAC addresses - REAL NETWORK ONLY
            var macAddresses = new List<string>();
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    nic.OperationalStatus == OperationalStatus.Up)
                {
                    var address = nic.GetPhysicalAddress().ToString();
                    if (!string.IsNullOrEmpty(address))
                    {
                        macAddresses.Add(address);
                    }
                }
            }
            if (macAddresses.Count == 0) throw new InvalidOperationException("No active network interfaces found");
            metadata.MacAddress = macAddresses.First();
            metadata.NetworkSignature = string.Join("|", macAddresses);

            Console.WriteLine("✅ Real network information extracted");
        }

        private async Task ExtractRealGPUInfo(MachineMetadata metadata)
        {
            // GPU information via WMI - REAL HARDWARE ONLY
            using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController"))
            {
                var gpuInfo = new List<string>();
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = obj["Name"]?.ToString() ?? throw new InvalidOperationException("GPU name not found");
                    var adapterRam = Convert.ToInt64(obj["AdapterRAM"]);
                    var driverVersion = obj["DriverVersion"]?.ToString() ?? throw new InvalidOperationException("GPU driver version not found");
                    gpuInfo.Add($"{name}_{adapterRam}_{driverVersion}");
                }
                if (gpuInfo.Count == 0) throw new InvalidOperationException("No GPU controllers found");
                metadata.AdditionalMetadata["gpu_info"] = string.Join("|", gpuInfo);
            }

            // Check for Vulkan support - REAL HARDWARE ONLY
            try
            {
                var vulkanSupport = await CheckVulkanSupport();
                metadata.AdditionalMetadata["vulkan_support"] = vulkanSupport;
                if (!vulkanSupport) throw new InvalidOperationException("Vulkan not supported");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Vulkan check failed: {ex.Message}");
            }

            // Check for OpenCL support - REAL HARDWARE ONLY
            try
            {
                var openclSupport = await CheckOpenCLSupport();
                metadata.AdditionalMetadata["opencl_support"] = openclSupport;
                if (!openclSupport) throw new InvalidOperationException("OpenCL not supported");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"OpenCL check failed: {ex.Message}");
            }

            Console.WriteLine("✅ Real GPU information extracted");
        }

        private async Task<bool> CheckVulkanSupport()
        {
            // Check for Vulkan runtime - ZERO RESOURCE USAGE
            try
            {
                // Check for vulkan-1.dll in system paths
                var systemPaths = new[] { 
                    Environment.SystemDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };

                foreach (var path in systemPaths)
                {
                    var vulkanPath = System.IO.Path.Combine(path, "vulkan-1.dll");
                    if (System.IO.File.Exists(vulkanPath))
                    {
                        Console.WriteLine($"✅ Vulkan runtime found: {vulkanPath}");
                        return true;
                    }
                }

                // Check for Vulkan in PATH
                var pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (pathEnv != null)
                {
                    foreach (var pathDir in pathEnv.Split(';'))
                    {
                        if (!string.IsNullOrEmpty(pathDir))
                        {
                            var vulkanPath = System.IO.Path.Combine(pathDir, "vulkan-1.dll");
                            if (System.IO.File.Exists(vulkanPath))
                            {
                                Console.WriteLine($"✅ Vulkan runtime found in PATH: {vulkanPath}");
                                return true;
                            }
                        }
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private async Task<bool> CheckOpenCLSupport()
        {
            // Check for OpenCL runtime - ZERO RESOURCE USAGE
            try
            {
                var systemPaths = new[] { 
                    Environment.SystemDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };

                foreach (var path in systemPaths)
                {
                    var openclPaths = new[] { "OpenCL.dll", "nvopencl.dll", "amdocl.dll" };
                    foreach (var openclPath in openclPaths.Select(dll => System.IO.Path.Combine(path, dll)))
                    {
                        if (System.IO.File.Exists(openclPath))
                        {
                            Console.WriteLine($"✅ OpenCL runtime found: {openclPath}");
                            return true;
                        }
                    }
                }

                // Check for OpenCL in PATH
                var pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (pathEnv != null)
                {
                    foreach (var pathDir in pathEnv.Split(';'))
                    {
                        if (!string.IsNullOrEmpty(pathDir))
                        {
                            var openclPaths = new[] { "OpenCL.dll", "nvopencl.dll", "amdocl.dll" };
                            foreach (var openclPath in openclPaths.Select(dll => System.IO.Path.Combine(pathDir, dll)))
                            {
                                if (System.IO.File.Exists(openclPath))
                                {
                                    Console.WriteLine($"✅ OpenCL runtime found in PATH: {openclPath}");
                                    return true;
                                }
                            }
                        }
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private async Task GenerateRealSignaturesAndHashes(MachineMetadata metadata)
        {
            // Hardware hash - REAL HARDWARE ONLY
            var hardwareData = $"{metadata.ProcessorId}_{metadata.MotherboardSerial}_{metadata.BiosSerial}_{metadata.SystemUuid}";
            metadata.HardwareHash = GenerateHash(hardwareData);

            // Software hash - REAL SOFTWARE ONLY
            var softwareData = $"{metadata.OsVersion}_{metadata.ComputerName}_{metadata.UserName}_{metadata.DomainName}";
            metadata.SoftwareHash = GenerateHash(softwareData);

            // Machine ID - REAL SYSTEM ONLY
            var machineData = $"{hardwareData}_{softwareData}_{metadata.MacAddress}";
            metadata.MachineId = GenerateHash(machineData);

            Console.WriteLine("✅ Real signatures and hashes generated");
        }

        private string GenerateCpuSignature(ManagementObject processor)
        {
            try
            {
                var name = processor["Name"]?.ToString() ?? "UNKNOWN";
                var manufacturer = processor["Manufacturer"]?.ToString() ?? "UNKNOWN";
                var cores = processor["NumberOfCores"]?.ToString() ?? "UNKNOWN";
                var logicalProcessors = processor["NumberOfLogicalProcessors"]?.ToString() ?? "UNKNOWN";
                var maxClockSpeed = processor["MaxClockSpeed"]?.ToString() ?? "UNKNOWN";
                
                return $"{manufacturer}_{name}_{cores}_{logicalProcessors}_{maxClockSpeed}";
            }
            catch
            {
                return "CPU_SIGNATURE_ERROR";
            }
        }

        private string GenerateHash(string data)
        {
            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(data);
                var hash = sha256.ComputeHash(bytes);
                return Convert.ToBase64String(hash);
            }
        }

        private string GenerateCombinedFingerprint(MachineMetadata metadata)
        {
            try
            {
                var fingerprintData = new StringBuilder();
                fingerprintData.AppendLine($"MachineID:{metadata.MachineId}");
                fingerprintData.AppendLine($"ProcessorID:{metadata.ProcessorId}");
                fingerprintData.AppendLine($"Motherboard:{metadata.MotherboardSerial}");
                fingerprintData.AppendLine($"BIOS:{metadata.BiosSerial}");
                fingerprintData.AppendLine($"SystemUUID:{metadata.SystemUuid}");
                fingerprintData.AppendLine($"MAC:{metadata.MacAddress}");
                fingerprintData.AppendLine($"OS:{metadata.OsVersion}");
                fingerprintData.AppendLine($"Computer:{metadata.ComputerName}");
                fingerprintData.AppendLine($"User:{metadata.UserName}");
                fingerprintData.AppendLine($"Domain:{metadata.DomainName}");
                fingerprintData.AppendLine($"CPU:{metadata.CpuSignature}");
                fingerprintData.AppendLine($"Memory:{metadata.MemorySignature}");
                fingerprintData.AppendLine($"Disk:{metadata.DiskSignature}");
                fingerprintData.AppendLine($"Network:{metadata.NetworkSignature}");
                fingerprintData.AppendLine($"HardwareHash:{metadata.HardwareHash}");
                fingerprintData.AppendLine($"SoftwareHash:{metadata.SoftwareHash}");
                fingerprintData.AppendLine($"Generated:{metadata.GeneratedAt:yyyy-MM-dd HH:mm:ss}");

                return GenerateHash(fingerprintData.ToString());
            }
            catch
            {
                return "FINGERPRINT_ERROR";
            }
        }

        private async Task<MachineMetadata> GenerateBasicMetadata()
        {
            return new MachineMetadata
            {
                MachineId = GenerateHash($"{Environment.MachineName}_{Environment.UserName}_{Environment.OSVersion}"),
                ProcessorId = "BASIC_EXTRACTION",
                MotherboardSerial = "BASIC_EXTRACTION",
                MacAddress = "BASIC_EXTRACTION",
                OsVersion = Environment.OSVersion.ToString(),
                ComputerName = Environment.MachineName,
                UserName = Environment.UserName,
                DomainName = Environment.UserDomainName,
                SystemUuid = "BASIC_EXTRACTION",
                BiosSerial = "BASIC_EXTRACTION",
                CpuSignature = "BASIC_EXTRACTION",
                MemorySignature = "BASIC_EXTRACTION",
                DiskSignature = "BASIC_EXTRACTION",
                NetworkSignature = "BASIC_EXTRACTION",
                HardwareHash = GenerateHash($"{Environment.MachineName}_BASIC_HARDWARE"),
                SoftwareHash = GenerateHash($"{Environment.OSVersion}_{Environment.UserName}"),
                CombinedMachineFingerprint = "BASIC_FINGERPRINT",
                GeneratedAt = DateTime.UtcNow,
                AdditionalMetadata = new Dictionary<string, object>
                {
                    ["extraction_mode"] = "BASIC",
                    ["extraction_reason"] = "WMI_ACCESS_DENIED"
                }
            };
        }

        public async Task<string> GenerateMachineBasedStakeKey(string prefix = "MACHINE_STAKE")
        {
            var metadata = await ExtractMachineMetadata();
            
            var stakeKeyData = new StringBuilder();
            stakeKeyData.Append(prefix);
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.MachineId.Substring(0, 8));
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.ProcessorId.Substring(0, 6));
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.HardwareHash.Substring(0, 8));
            stakeKeyData.Append("_");
            stakeKeyData.Append(DateTime.UtcNow.Ticks.ToString("X"));
            
            return stakeKeyData.ToString();
        }

        public async Task<string> GenerateUserBasedStakeKey(string prefix = "USER_STAKE")
        {
            var metadata = await ExtractMachineMetadata();
            
            var stakeKeyData = new StringBuilder();
            stakeKeyData.Append(prefix);
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.UserName);
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.ComputerName);
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.SoftwareHash.Substring(0, 8));
            stakeKeyData.Append("_");
            stakeKeyData.Append(DateTime.UtcNow.Ticks.ToString("X"));
            
            return stakeKeyData.ToString();
        }

        public async Task<string> GenerateTimeBasedStakeKey(string prefix = "TIME_STAKE")
        {
            var metadata = await ExtractMachineMetadata();
            
            var stakeKeyData = new StringBuilder();
            stakeKeyData.Append(prefix);
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.MachineId.Substring(0, 8));
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.ProcessorId.Substring(0, 6));
            stakeKeyData.Append("_");
            stakeKeyData.Append(metadata.HardwareHash.Substring(0, 8));
            stakeKeyData.Append("_");
            stakeKeyData.Append(DateTime.UtcNow.ToString("yyyyMMddHHmmss"));
            stakeKeyData.Append("_");
            stakeKeyData.Append(DateTime.UtcNow.Ticks.ToString("X"));
            
            return stakeKeyData.ToString();
        }

        public void DisplayMachineMetadata(MachineMetadata metadata)
        {
            Console.WriteLine("\n=== MACHINE METADATA ===");
            Console.WriteLine($"Machine ID: {metadata.MachineId}");
            Console.WriteLine($"Processor ID: {metadata.ProcessorId}");
            Console.WriteLine($"Motherboard Serial: {metadata.MotherboardSerial}");
            Console.WriteLine($"MAC Address: {metadata.MacAddress}");
            Console.WriteLine($"OS Version: {metadata.OsVersion}");
            Console.WriteLine($"Computer Name: {metadata.ComputerName}");
            Console.WriteLine($"User Name: {metadata.UserName}");
            Console.WriteLine($"Domain Name: {metadata.DomainName}");
            Console.WriteLine($"System UUID: {metadata.SystemUuid}");
            Console.WriteLine($"BIOS Serial: {metadata.BiosSerial}");
            Console.WriteLine($"CPU Signature: {metadata.CpuSignature}");
            Console.WriteLine($"Memory Signature: {metadata.MemorySignature}");
            Console.WriteLine($"Disk Signature: {metadata.DiskSignature}");
            Console.WriteLine($"Network Signature: {metadata.NetworkSignature}");
            Console.WriteLine($"Hardware Hash: {metadata.HardwareHash}");
            Console.WriteLine($"Software Hash: {metadata.SoftwareHash}");
            Console.WriteLine($"Combined Fingerprint: {metadata.CombinedMachineFingerprint}");
            Console.WriteLine($"Generated At: {metadata.GeneratedAt}");
            
            if (metadata.AdditionalMetadata.Count > 0)
            {
                Console.WriteLine("Additional Metadata:");
                foreach (var meta in metadata.AdditionalMetadata)
                {
                    Console.WriteLine($"  {meta.Key}: {meta.Value}");
                }
            }
            Console.WriteLine("=== END METADATA ===\n");
        }
    }
}
