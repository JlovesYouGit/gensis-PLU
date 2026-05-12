using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class GPUResource
    {
        public string GPUId { get; set; }
        public string Name { get; set; }
        public long TotalMemoryMB { get; set; }
        public long UsedMemoryMB { get; set; }
        public float UtilizationPercent { get; set; }
        public float TemperatureCelsius { get; set; }
        public bool IsAvailable { get; set; }
        public DateTime LastUpdated { get; set; }
    }

    public class GPUBuffer
    {
        public string BufferId { get; set; }
        public byte[] Data { get; set; }
        public long SizeBytes { get; set; }
        public string GPUId { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsLocked { get; set; }
        public bool IsProtected { get; set; }
        public string ProtectionKey { get; set; }
    }

    public class GPUResourceManager : IDisposable
    {
        private readonly Dictionary<string, GPUResource> _gpuResources;
        private readonly Dictionary<string, GPUBuffer> _gpuBuffers;
        private readonly object _lockObject = new object();
        private bool _disposed = false;

        public GPUResourceManager()
        {
            _gpuResources = new Dictionary<string, GPUResource>();
            _gpuBuffers = new Dictionary<string, GPUBuffer>();
            _engraver = new InternalEngraver(this);
            InitializeGPUResources();
        }

        private void InitializeGPUResources()
        {
            // Detect available GPUs
            var detectedGPUs = DetectGPUs();
            
            foreach (var gpu in detectedGPUs)
            {
                _gpuResources[gpu.GPUId] = gpu;
            }
        }

        private List<GPUResource> DetectGPUs()
        {
            var gpus = new List<GPUResource>();
            
            try
            {
                // Try to detect NVIDIA GPUs via nvidia-smi
                var nvidiaGPUs = DetectNvidiaGPUs();
                gpus.AddRange(nvidiaGPUs);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"NVIDIA GPU detection failed: {ex.Message}");
            }

            try
            {
                // Try to detect AMD GPUs
                var amdGPUs = DetectAMDGPUs();
                gpus.AddRange(amdGPUs);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AMD GPU detection failed: {ex.Message}");
            }

            // Fallback to simulated GPU if none detected
            if (gpus.Count == 0)
            {
                gpus.Add(CreateSimulatedGPU());
            }

            return gpus;
        }

        private List<GPUResource> DetectNvidiaGPUs()
        {
            var gpus = new List<GPUResource>();
            
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=name,memory.total,memory.used,utilization.gpu,temperature.gpu --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };

                using (var process = Process.Start(psi))
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();

                    var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var parts = lines[i].Split(',', StringSplitOptions.TrimEntries);
                        if (parts.Length >= 5)
                        {
                            gpus.Add(new GPUResource
                            {
                                GPUId = $"nvidia_{i}",
                                Name = parts[0],
                                TotalMemoryMB = long.Parse(parts[1]),
                                UsedMemoryMB = long.Parse(parts[2]),
                                UtilizationPercent = float.Parse(parts[3]),
                                TemperatureCelsius = float.Parse(parts[4]),
                                IsAvailable = true,
                                LastUpdated = DateTime.UtcNow
                            });
                        }
                    }
                }
            }
            catch
            {
                // nvidia-smi not available
            }

            return gpus;
        }

        private List<GPUResource> DetectAMDGPUs()
        {
            var gpus = new List<GPUResource>();
            
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "rocm-smi",
                    Arguments = "--showproductname --showmeminfo vram --showuse --showtemp",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };

                using (var process = Process.Start(psi))
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    
                    // Parse AMD GPU output (simplified)
                    if (output.Contains("GPU"))
                    {
                        gpus.Add(new GPUResource
                        {
                            GPUId = "amd_0",
                            Name = "AMD GPU",
                            TotalMemoryMB = 8192,
                            UsedMemoryMB = 1024,
                            UtilizationPercent = 25.0f,
                            TemperatureCelsius = 65.0f,
                            IsAvailable = true,
                            LastUpdated = DateTime.UtcNow
                        });
                    }
                }
            }
            catch
            {
                // rocm-smi not available
            }

            return gpus;
        }

        private GPUResource CreateSimulatedGPU()
        {
            return new GPUResource
            {
                GPUId = "simulated_0",
                Name = "Simulated GPU",
                TotalMemoryMB = 4096,
                UsedMemoryMB = 512,
                UtilizationPercent = 15.0f,
                TemperatureCelsius = 45.0f,
                IsAvailable = true,
                LastUpdated = DateTime.UtcNow
            };
        }

        public async Task<string> AllocateBuffer(byte[] data, string preferredGPUId = null, bool protect = false, string protectionKey = null)
        {
            lock (_lockObject)
            {
                var gpuId = SelectOptimalGPU(preferredGPUId);
                if (gpuId == null)
                    throw new InvalidOperationException("No available GPU resources");

                var bufferId = Guid.NewGuid().ToString();
                var buffer = new GPUBuffer
                {
                    BufferId = bufferId,
                    Data = data,
                    SizeBytes = data.Length,
                    GPUId = gpuId,
                    CreatedAt = DateTime.UtcNow,
                    IsLocked = false,
                    IsProtected = protect,
                    ProtectionKey = protectionKey
                };

                _gpuBuffers[bufferId] = buffer;
                
                // Update GPU memory usage
                if (_gpuResources.TryGetValue(gpuId, out var gpu))
                {
                    gpu.UsedMemoryMB += (data.Length / (1024 * 1024));
                    gpu.LastUpdated = DateTime.UtcNow;
                }

                return bufferId;
            }
        }

        public async Task<byte[]> RetrieveBuffer(string bufferId)
        {
            lock (_lockObject)
            {
                if (_gpuBuffers.TryGetValue(bufferId, out var buffer))
                {
                    return buffer.Data;
                }
                return null;
            }
        }

        public async Task<bool> ReleaseBuffer(string bufferId, string protectionKey = null)
        {
            lock (_lockObject)
            {
                if (_gpuBuffers.TryGetValue(bufferId, out var buffer))
                {
                    // Check if buffer is protected
                    if (buffer.IsProtected)
                    {
                        // If protection key is provided, verify it matches
                        if (buffer.ProtectionKey != protectionKey)
                        {
                            Console.WriteLine($"Buffer {bufferId} is protected and cannot be released without correct protection key");
                            return false;
                        }
                    }

                    // Update GPU memory usage
                    if (_gpuResources.TryGetValue(buffer.GPUId, out var gpu))
                    {
                        gpu.UsedMemoryMB -= (buffer.SizeBytes / (1024 * 1024));
                        gpu.LastUpdated = DateTime.UtcNow;
                    }

                    _gpuBuffers.Remove(bufferId);
                    Console.WriteLine($"Buffer {bufferId} released {(buffer.IsProtected ? "(protected)" : "")}");
                    return true;
                }
                return false;
            }
        }

        public async Task<bool> ProtectBuffer(string bufferId, string protectionKey)
        {
            lock (_lockObject)
            {
                if (_gpuBuffers.TryGetValue(bufferId, out var buffer))
                {
                    buffer.IsProtected = true;
                    buffer.ProtectionKey = protectionKey;
                    Console.WriteLine($"Buffer {bufferId} is now protected with key: {protectionKey}");
                    return true;
                }
                return false;
            }
        }

        public async Task<bool> UnprotectBuffer(string bufferId, string protectionKey)
        {
            lock (_lockObject)
            {
                if (_gpuBuffers.TryGetValue(bufferId, out var buffer))
                {
                    if (buffer.IsProtected && buffer.ProtectionKey == protectionKey)
                    {
                        buffer.IsProtected = false;
                        buffer.ProtectionKey = null;
                        Console.WriteLine($"Buffer {bufferId} protection removed");
                        return true;
                    }
                    else if (buffer.IsProtected)
                    {
                        Console.WriteLine($"Failed to unprotect buffer {bufferId}: incorrect protection key");
                        return false;
                    }
                }
                return false;
            }
        }

        public async Task<List<GPUBuffer>> GetProtectedBuffers()
        {
            lock (_lockObject)
            {
                return _gpuBuffers.Values.Where(b => b.IsProtected).ToList();
            }
        }

        public async Task<bool> IsBufferProtected(string bufferId)
        {
            lock (_lockObject)
            {
                return _gpuBuffers.TryGetValue(bufferId, out var buffer) && buffer.IsProtected;
            }
        }
        private string SelectOptimalGPU(string preferredGPUId)
        {
            if (!string.IsNullOrEmpty(preferredGPUId) && 
                _gpuResources.TryGetValue(preferredGPUId, out var preferredGPU) && 
                preferredGPU.IsAvailable)
            {
                return preferredGPUId;
            }

            // Select GPU with most available memory
            string optimalGPUId = null;
            long maxAvailableMemory = 0;

            foreach (var gpu in _gpuResources.Values)
            {
                if (gpu.IsAvailable)
                {
                    var availableMemory = gpu.TotalMemoryMB - gpu.UsedMemoryMB;
                    if (availableMemory > maxAvailableMemory)
                    {
                        maxAvailableMemory = availableMemory;
                        optimalGPUId = gpu.GPUId;
                    }
                }
            }

            return optimalGPUId ?? "default_gpu";
        }

        private class InternalEngraver
        {
            private readonly GPUResourceManager _manager;

            public InternalEngraver(GPUResourceManager manager)
            {
                _manager = manager;
            }

            private string EngraveData(byte[] data, string engravingKey)
            {
                // Internal engraving process - creates unique signature
                using (var sha256 = System.Security.Cryptography.SHA256.Create())
                {
                    var keyBytes = System.Text.Encoding.UTF8.GetBytes(engravingKey);
                    var combined = new byte[data.Length + keyBytes.Length];
                    Buffer.BlockCopy(data, 0, combined, 0, data.Length);
                    Buffer.BlockCopy(keyBytes, 0, combined, data.Length, keyBytes.Length);
                    
                    var hash = sha256.ComputeHash(combined);
                    return Convert.ToBase64String(hash);
                }
            }

            private byte[] ConvertToEngravedFormat(byte[] originalData, string engravingKey)
            {
                // Convert data with internal engraving
                var engraving = EngraveData(originalData, engravingKey);
                var engravingBytes = System.Text.Encoding.UTF8.GetBytes(engraving);
                
                var result = new byte[originalData.Length + engravingBytes.Length];
                Buffer.BlockCopy(originalData, 0, result, 0, originalData.Length);
                Buffer.BlockCopy(engravingBytes, 0, result, originalData.Length, engravingBytes.Length);
                
                return result;
            }

            public async Task<string> CreateProtectedBuffer(byte[] data, string protectionKey, string engravingKey = null)
            {
                // Create engraved data if key provided
                var engravedData = string.IsNullOrEmpty(engravingKey) 
                    ? data 
                    : ConvertToEngravedFormat(data, engravingKey);

                // Allocate protected buffer with engraved data
                var bufferId = await _manager.AllocateBuffer(engravedData, string.Empty, true, protectionKey);
                
                // Store engraving metadata
                lock (_manager._lockObject)
                {
                    if (_manager._gpuBuffers.TryGetValue(bufferId, out var buffer))
                    {
                        buffer.ProtectionKey = $"{protectionKey}:{engravingKey ?? "default"}";
                    }
                }

                return bufferId;
            }

            public async Task<bool> VerifyEngraving(string bufferId, string engravingKey)
            {
                lock (_manager._lockObject)
                {
                    if (_manager._gpuBuffers.TryGetValue(bufferId, out var buffer))
                    {
                        var parts = buffer.ProtectionKey?.Split(':');
                        if (parts?.Length >= 2)
                        {
                            var storedKey = parts[1];
                            return storedKey == engravingKey;
                        }
                    }
                    return false;
                }
            }

            public async Task<byte[]> ExtractOriginalData(string bufferId, string protectionKey, string engravingKey)
            {
                lock (_manager._lockObject)
                {
                    if (_manager._gpuBuffers.TryGetValue(bufferId, out var buffer))
                    {
                        // Verify protection and engraving keys
                        var parts = buffer.ProtectionKey?.Split(':');
                        if (parts?.Length >= 2 && parts[0] == protectionKey && parts[1] == engravingKey)
                        {
                            // Extract original data (remove engraving)
                            var engraving = EngraveData(buffer.Data, engravingKey);
                            var engravingBytes = System.Text.Encoding.UTF8.GetBytes(engraving);
                            
                            if (buffer.Data.Length >= engravingBytes.Length)
                            {
                                var originalData = new byte[buffer.Data.Length - engravingBytes.Length];
                                Buffer.BlockCopy(buffer.Data, 0, originalData, 0, originalData.Length);
                                return originalData;
                            }
                        }
                    }
                    return null;
                }
            }
        }

        private readonly InternalEngraver _engraver;

        public async Task<string> CreateEngravedBuffer(byte[] data, string protectionKey, string engravingKey)
        {
            return await _engraver.CreateProtectedBuffer(data, protectionKey, engravingKey);
        }

        public async Task<bool> VerifyBufferEngraving(string bufferId, string engravingKey)
        {
            return await _engraver.VerifyEngraving(bufferId, engravingKey);
        }

        public async Task<byte[]> ExtractEngravedData(string bufferId, string protectionKey, string engravingKey)
        {
            return await _engraver.ExtractOriginalData(bufferId, protectionKey, engravingKey);
        }

        public async Task UpdateGPUStatus()
        {
            // Update GPU status in real-time
            foreach (var gpu in _gpuResources.Values)
            {
                if (gpu.GPUId.StartsWith("nvidia_"))
                {
                    await UpdateNvidiaGPUStatus(gpu);
                }
                else if (gpu.GPUId.StartsWith("amd_"))
                {
                    await UpdateAMDGPUStatus(gpu);
                }
                else
                {
                    // Update simulated GPU
                    gpu.UtilizationPercent = Math.Max(0, gpu.UtilizationPercent + (new Random().Next(-5, 5)));
                    gpu.TemperatureCelsius = Math.Max(30, Math.Min(85, gpu.TemperatureCelsius + (new Random().Next(-2, 2))));
                    gpu.LastUpdated = DateTime.UtcNow;
                }
            }
        }

        private async Task UpdateNvidiaGPUStatus(GPUResource gpu)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=memory.used,utilization.gpu,temperature.gpu --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };

                using (var process = Process.Start(psi))
                {
                    var output = await process.StandardOutput.ReadToEndAsync();
                    process.WaitForExit();

                    var parts = output.Split(',', StringSplitOptions.TrimEntries);
                    if (parts.Length >= 3)
                    {
                        gpu.UsedMemoryMB = long.Parse(parts[0]);
                        gpu.UtilizationPercent = float.Parse(parts[1]);
                        gpu.TemperatureCelsius = float.Parse(parts[2]);
                        gpu.LastUpdated = DateTime.UtcNow;
                    }
                }
            }
            catch
            {
                // Failed to update status
            }
        }

        private async Task UpdateAMDGPUStatus(GPUResource gpu)
        {
            // Similar implementation for AMD GPUs
            await Task.Delay(10);
        }

        public List<GPUResource> GetGPUStatus()
        {
            lock (_lockObject)
            {
                return new List<GPUResource>(_gpuResources.Values);
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                lock (_lockObject)
                {
                    _gpuBuffers.Clear();
                    _gpuResources.Clear();
                    _disposed = true;
                }
            }
        }
    }
}
