using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class NexusFlag
    {
        public string FlagId { get; set; }
        public string FlagType { get; set; }
        public byte[] FlagData { get; set; }
        public string SourceAddress { get; set; }
        public DateTime Timestamp { get; set; }
        public bool IsProcessed { get; set; }
        public string GPUId { get; set; }
        public int Priority { get; set; }
    }

    public class NexusFrame
    {
        public string FrameId { get; set; }
        public List<NexusFlag> Flags { get; set; }
        public string MainAddress { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsReparsed { get; set; }
        public string ReparseResult { get; set; }
    }

    public class NexusFramer
    {
        private readonly FragmentMeter _fragmentMeter;
        private readonly GPUResourceManager _gpuManager;
        private readonly LuaExecutor _luaExecutor;
        private readonly ConcurrentDictionary<string, NexusFlag> _flagQueue;
        private readonly ConcurrentDictionary<string, NexusFrame> _frames;
        private readonly string _mainAddress = "15ubicBBWFnvoZLT7GiU2qxjRaKJPdkDMG";

        public NexusFramer(FragmentMeter fragmentMeter, GPUResourceManager gpuManager, LuaExecutor luaExecutor)
        {
            _fragmentMeter = fragmentMeter;
            _gpuManager = gpuManager;
            _luaExecutor = luaExecutor;
            _flagQueue = new ConcurrentDictionary<string, NexusFlag>();
            _frames = new ConcurrentDictionary<string, NexusFrame>();
        }

        public async Task<NexusFrame> PullParallelFlags(string sourceAddress)
        {
            var frameId = Guid.NewGuid().ToString();
            var frame = new NexusFrame
            {
                FrameId = frameId,
                Flags = new List<NexusFlag>(),
                MainAddress = _mainAddress,
                CreatedAt = DateTime.UtcNow,
                IsReparsed = false
            };

            // Generate parallel flags from two prior sources
            var flagTasks = new List<Task<NexusFlag>>();

            // Pull flags from first prior source
            flagTasks.Add(GenerateFlagFromPriorSource(sourceAddress, "prior_1", 1));
            
            // Pull flags from second prior source
            flagTasks.Add(GenerateFlagFromPriorSource(sourceAddress, "prior_2", 2));

            // Pull flags from main address
            flagTasks.Add(GenerateFlagFromPriorSource(_mainAddress, "main", 3));

            // Wait for all parallel flag operations
            var flags = await Task.WhenAll(flagTasks);

            // Add valid flags to frame
            foreach (var flag in flags.Where(f => f != null))
            {
                frame.Flags.Add(flag);
                _flagQueue[flag.FlagId] = flag;
            }

            _frames[frameId] = frame;
            return frame;
        }

        private async Task<NexusFlag> GenerateFlagFromPriorSource(string address, string sourceType, int priority)
        {
            try
            {
                var flag = new NexusFlag
                {
                    FlagId = Guid.NewGuid().ToString(),
                    FlagType = sourceType,
                    SourceAddress = address,
                    Timestamp = DateTime.UtcNow,
                    IsProcessed = false,
                    Priority = priority
                };

                // Generate flag data based on address
                var addressBytes = System.Text.Encoding.UTF8.GetBytes(address);
                var timestampBytes = BitConverter.GetBytes(DateTime.UtcNow.ToBinary());
                
                flag.FlagData = new byte[addressBytes.Length + timestampBytes.Length];
                Buffer.BlockCopy(addressBytes, 0, flag.FlagData, 0, addressBytes.Length);
                Buffer.BlockCopy(timestampBytes, 0, flag.FlagData, addressBytes.Length, timestampBytes.Length);

                // Allocate GPU buffer for flag
                var gpuId = GetOptimalGPU();
                flag.GPUId = gpuId;
                await _gpuManager.AllocateBuffer(flag.FlagData);

                return flag;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating flag from {sourceType}: {ex.Message}");
                return null;
            }
        }

        private string GetOptimalGPU()
        {
            var gpuStatus = _gpuManager.GetGPUStatus();
            return gpuStatus.FirstOrDefault()?.GPUId ?? "simulated_0";
        }

        public async Task<string> ReparseFrame(NexusFrame frame)
        {
            if (frame.IsReparsed)
            {
                return frame.ReparseResult;
            }

            Console.WriteLine($"Starting reparse for frame {frame.FrameId} with {frame.Flags.Count} flags");

            // Process flags in parallel by priority
            var priorityGroups = frame.Flags.GroupBy(f => f.Priority).OrderBy(g => g.Key);
            var reparseResults = new List<string>();

            foreach (var group in priorityGroups)
            {
                var processingTasks = group.Select(flag => ProcessFlagThroughGPU(flag));
                var results = await Task.WhenAll(processingTasks);
                reparseResults.AddRange(results);
            }

            // Execute main reparse Lua script with the Bitcoin address
            var reparseScript = $@"
-- Nexus Frame Reparse Logic
local main_address = ""15ubicBBWFnvoZLT7GiU2qxjRaKJPdkDMG""
local frame_id = ""{frame.FrameId}""
local flag_count = {frame.Flags.Count}

function reparse_nexus_frame(addr, fid, count)
    print(""Reparse initiated for address: "" .. addr)
    print(""Frame ID: "" .. fid)
    print(""Flag count: "" .. count)
    
    -- Validate main address
    if string.len(addr) >= 26 and string.len(addr) <= 35 then
        print(""Valid Bitcoin address detected"")
        
        if count > 2 then
            return ""REPARSE_SUCCESS"", ""Multi-flag frame processed successfully""
        else
            return ""REPARSE_PARTIAL"", ""Insufficient flags for full processing""
        end
    else
        return ""REPARSE_ERROR"", ""Invalid address format""
    end
end

local result, reason = reparse_nexus_frame(main_address, frame_id, flag_count)
print(""Reparse Result: "" .. result)
print(""Reparse Reason: "" .. reason)

-- Return values
reparse_result = result
reparse_reason = reason
address_valid = (string.find(reason, ""Valid"") ~= nil)
";

            var luaParams = new Dictionary<string, object>
            {
                ["main_address"] = _mainAddress,
                ["frame_id"] = frame.FrameId,
                ["flag_count"] = frame.Flags.Count
            };

            var luaResult = await _luaExecutor.ExecuteLuaCode(reparseScript, luaParams);
            
            frame.IsReparsed = true;
            frame.ReparseResult = luaResult.Success ? luaResult.Output : $"Error: {luaResult.Error}";

            Console.WriteLine($"Frame reparse completed: {frame.ReparseResult}");
            return frame.ReparseResult;
        }

        private async Task<string> ProcessFlagThroughGPU(NexusFlag flag)
        {
            try
            {
                // Process flag through GPU compute pipeline
                var computeLine = $"NEXUS_FLAG_{flag.FlagType}_{flag.FlagId}";
                var processedData = await _fragmentMeter.ProcessBlockObject(flag.FlagData, computeLine);

                if (processedData.IsDetected)
                {
                    flag.IsProcessed = true;
                    
                    // Store processed flag in GPU RAM via DCI pipeline
                    var dciPipeline = new DCIPipelineImplementation(_gpuManager);
                    await dciPipeline.StoreToGPURam($"nexus_flag_{flag.FlagId}", processedData.Data);
                    
                    return $"Flag {flag.FlagId} processed successfully on GPU {flag.GPUId}";
                }
                else
                {
                    return $"Flag {flag.FlagId} processing failed - not detected";
                }
            }
            catch (Exception ex)
            {
                return $"Flag {flag.FlagId} processing error: {ex.Message}";
            }
        }

        public async Task<NexusFrame> ProcessNexusFrame(string sourceAddress)
        {
            Console.WriteLine($"Processing Nexus Frame from source: {sourceAddress}");
            
            // Step 1: Pull all parallel flags from two prior sources
            var frame = await PullParallelFlags(sourceAddress);
            Console.WriteLine($"Pulled {frame.Flags.Count} flags into frame {frame.FrameId}");

            // Step 2: Reparse frame through main GPU pipeline
            var reparseResult = await ReparseFrame(frame);
            Console.WriteLine($"Frame reparse result: {reparseResult}");

            return frame;
        }

        public NexusFrame GetFrame(string frameId)
        {
            return _frames.TryGetValue(frameId, out var frame) ? frame : null;
        }

        public IEnumerable<NexusFrame> GetAllFrames()
        {
            return _frames.Values.ToList();
        }

        public async Task<string> ExecuteNexusLuaScript(string script, Dictionary<string, object> parameters)
        {
            // Add main address to parameters
            if (!parameters.ContainsKey("main_address"))
            {
                parameters["main_address"] = _mainAddress;
            }

            var result = await _luaExecutor.ExecuteLuaCode(script, parameters);
            return result.Success ? result.Output : $"Error: {result.Error}";
        }

        public void Dispose()
        {
            _flagQueue.Clear();
            _frames.Clear();
        }
    }
}
