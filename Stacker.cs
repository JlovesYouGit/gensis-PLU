using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class TokenStack
    {
        public string StackId { get; set; } = string.Empty;
        public string OwnerAddress { get; set; } = string.Empty;
        public string NetworkType { get; set; } = "Bitcoin_Network_Internal";
        public string ProjectType { get; set; } = "CI_Pipeline_Object_Token";
        public List<string> TokenIds { get; set; } = new List<string>();
        public BigInteger TotalWeight { get; set; }
        public BigInteger CurrentValue { get; set; }
        public BigInteger MaxCap { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastRefill { get; set; }
        public bool IsStaked { get; set; }
        public string StakeKey { get; set; } = string.Empty;
        public int StackLevel { get; set; }
        public Dictionary<string, object> StackMetadata { get; set; } = new Dictionary<string, object>();
        public bool IsActive => TokenIds.Count > 0 && TotalWeight > 0;
    }

    public class ComputeElement
    {
        public string ElementId { get; set; } = string.Empty;
        public string ElementType { get; set; } = "CI_Pipeline_Compute";
        public string RequiredTokenId { get; set; } = string.Empty;
        public string NetworkType { get; set; } = "Bitcoin_Network_Internal";
        public string ProjectType { get; set; } = "CI_Pipeline_Object_Token";
        public BigInteger WeightMultiplier { get; set; }
        public BigInteger ProcessingWeight { get; set; }
        public int Priority { get; set; }
        public bool IsActive { get; set; }
        public bool CanStack { get; set; } = true;
        public Dictionary<string, object> ElementConfig { get; set; } = new Dictionary<string, object>();
    }

    public class RefillRequest
    {
        public string RequestId { get; set; } = string.Empty;
        public string StackId { get; set; } = string.Empty;
        public string NetworkType { get; set; } = "Bitcoin_Network_Internal";
        public string ProjectType { get; set; } = "CI_Pipeline_Object_Token";
        public BigInteger RequestedWeight { get; set; }
        public BigInteger CurrentWeight { get; set; }
        public BigInteger AdditionalWeight { get; set; }
        public DateTime RequestedAt { get; set; }
        public bool IsProcessed { get; set; }
        public string ProcessingResult { get; set; } = string.Empty;
        public string RefillReason { get; set; } = string.Empty;
        public Dictionary<string, object> RequestMetadata { get; set; } = new Dictionary<string, object>();
    }

    public class Stacker
    {
        private readonly ConcurrentDictionary<string, TokenStack> _tokenStacks;
        private readonly ConcurrentDictionary<string, ComputeElement> _computeElements;
        private readonly ConcurrentDictionary<string, RefillRequest> _refillRequests;
        private readonly TokenFileSystem _tokenFileSystem;
        private readonly ObjectPuller _objectPuller;
        private readonly RuleBook _ruleBook;
        private readonly MachineMetadataExtractor _metadataExtractor;
        private readonly BigInteger _globalMaxCap;
        private readonly string _masterStakeKey;

        public Stacker(TokenFileSystem tokenFileSystem, ObjectPuller objectPuller, RuleBook ruleBook)
        {
            _tokenFileSystem = tokenFileSystem;
            _objectPuller = objectPuller;
            _ruleBook = ruleBook;
            _metadataExtractor = new MachineMetadataExtractor();
            _tokenStacks = new ConcurrentDictionary<string, TokenStack>();
            _computeElements = new ConcurrentDictionary<string, ComputeElement>();
            _refillRequests = new ConcurrentDictionary<string, RefillRequest>();
            _globalMaxCap = BigInteger.Parse("1000000000000000000000000"); // 1 million tokens max cap
            
            // Generate master stake key from machine metadata
            _masterStakeKey = GenerateMasterStakeKey().GetAwaiter().GetResult();
            
            Console.WriteLine("Stacker initialized with machine-based stake key generation");
            
            InitializeDefaultComputeElements();
        }

        private async Task<string> GenerateMasterStakeKey()
        {
            var metadata = await _metadataExtractor.ExtractMachineMetadata();
            var stakeKey = await _metadataExtractor.GenerateMachineBasedStakeKey("MASTER_STAKE");
            Console.WriteLine($"Generated master stake key from real hardware: {stakeKey}");
            return stakeKey;
        }

        private void InitializeDefaultComputeElements()
        {
            // GPU Compute Element for CI Pipeline Object Token
            AddComputeElement(new ComputeElement
            {
                ElementId = "CI_PIPELINE_GPU_COMPUTE_001",
                ElementType = "CI_Pipeline_GPU_Processing",
                RequiredTokenId = "CI_PIPELINE_TOKEN_GPU",
                NetworkType = "Bitcoin_Network_Internal",
                ProjectType = "CI_Pipeline_Object_Token",
                WeightMultiplier = BigInteger.Parse("2"),
                ProcessingWeight = BigInteger.Parse("100"),
                Priority = 1,
                IsActive = true,
                CanStack = true,
                ElementConfig = new Dictionary<string, object>
                {
                    ["compute_type"] = "CI_PIPELINE_GPU",
                    ["network"] = "Bitcoin_Network_Internal",
                    ["project"] = "CI_Pipeline_Object_Token",
                    ["optimization"] = "ENABLED"
                }
            });

            // CPU Compute Element for CI Pipeline Object Token
            AddComputeElement(new ComputeElement
            {
                ElementId = "CI_PIPELINE_CPU_COMPUTE_001",
                ElementType = "CI_Pipeline_CPU_Processing",
                RequiredTokenId = "CI_PIPELINE_TOKEN_CPU",
                NetworkType = "Bitcoin_Network_Internal",
                ProjectType = "CI_Pipeline_Object_Token",
                WeightMultiplier = BigInteger.Parse("1"),
                ProcessingWeight = BigInteger.Parse("50"),
                Priority = 2,
                IsActive = true,
                CanStack = true,
                ElementConfig = new Dictionary<string, object>
                {
                    ["compute_type"] = "CI_PIPELINE_CPU",
                    ["network"] = "Bitcoin_Network_Internal",
                    ["project"] = "CI_Pipeline_Object_Token",
                    ["optimization"] = "ENABLED"
                }
            });

            // Memory Compute Element for CI Pipeline Object Token
            AddComputeElement(new ComputeElement
            {
                ElementId = "CI_PIPELINE_MEMORY_COMPUTE_001",
                ElementType = "CI_Pipeline_Memory_Processing",
                RequiredTokenId = "CI_PIPELINE_TOKEN_MEMORY",
                NetworkType = "Bitcoin_Network_Internal",
                ProjectType = "CI_Pipeline_Object_Token",
                WeightMultiplier = BigInteger.Parse("1"),
                ProcessingWeight = BigInteger.Parse("75"),
                Priority = 3,
                IsActive = true,
                CanStack = true,
                ElementConfig = new Dictionary<string, object>
                {
                    ["compute_type"] = "CI_PIPELINE_MEMORY",
                    ["network"] = "Bitcoin_Network_Internal",
                    ["project"] = "CI_Pipeline_Object_Token",
                    ["optimization"] = "ENABLED"
                }
            });

            Console.WriteLine("CI Pipeline Object Token compute elements initialized for Bitcoin Network Internal");
        }

        public async Task<string> CreateTokenStack(string ownerAddress, List<string> tokenIds, BigInteger initialWeight)
        {
            var stackId = $"CI_PIPELINE_{Guid.NewGuid().ToString("N")[..12]}";
            
            var stack = new TokenStack
            {
                StackId = stackId,
                OwnerAddress = ownerAddress,
                NetworkType = "Bitcoin_Network_Internal",
                ProjectType = "CI_Pipeline_Object_Token",
                TokenIds = tokenIds,
                TotalWeight = initialWeight,
                CurrentValue = initialWeight,
                MaxCap = _globalMaxCap,
                CreatedAt = DateTime.UtcNow,
                LastRefill = DateTime.UtcNow,
                IsStaked = false,
                StakeKey = string.Empty,
                StackLevel = 1,
                StackMetadata = new Dictionary<string, object>
                {
                    ["created_by"] = "CI_PIPELINE_STACKER",
                    ["network_type"] = "Bitcoin_Network_Internal",
                    ["project_type"] = "CI_Pipeline_Object_Token",
                    ["initial_weight"] = initialWeight.ToString(),
                    ["creation_timestamp"] = DateTime.UtcNow,
                    ["ci_pipeline_compatible"] = true
                }
            };

            _tokenStacks[stackId] = stack;
            
            Console.WriteLine($"Created CI Pipeline Object Token stack: {stackId}");
            Console.WriteLine($"Network: {stack.NetworkType}");
            Console.WriteLine($"Project: {stack.ProjectType}");
            Console.WriteLine($"Owner: {ownerAddress}");
            Console.WriteLine($"Tokens: {tokenIds.Count}");
            Console.WriteLine($"Initial Weight: {initialWeight}");
            
            return stackId;
        }

        private string GenerateStackStakeKey()
        {
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                var keyBytes = new byte[24];
                rng.GetBytes(keyBytes);
                return Convert.ToBase64String(keyBytes);
            }
        }

        public async Task<bool> ApplyComputeElement(string stackId, string elementId)
        {
            if (!_tokenStacks.TryGetValue(stackId, out var stack))
            {
                return false;
            }

            if (!_computeElements.TryGetValue(elementId, out var element))
            {
                return false;
            }

            if (!element.CanStack)
            {
                Console.WriteLine($"Element {elementId} cannot be stacked");
                return false;
            }

            // Check minimum weight requirement
            var minWeight = element.ElementConfig.ContainsKey("min_stack_weight") 
                ? (BigInteger)element.ElementConfig["min_stack_weight"] 
                : 0;

            if (stack.TotalWeight < minWeight)
            {
                Console.WriteLine($"Stack {stackId} weight {stack.TotalWeight} below minimum {minWeight}");
                return false;
            }

            // Apply element processing weight
            var additionalWeight = element.ProcessingWeight;
            stack.TotalWeight += additionalWeight;
            stack.CurrentValue += additionalWeight;
            stack.StackLevel++;

            // Update stack metadata
            stack.StackMetadata[$"last_element_{elementId}"] = DateTime.UtcNow;
            stack.StackMetadata[$"total_elements_applied"] = stack.StackLevel;

            Console.WriteLine($"Applied compute element {elementId} to stack {stackId}, new weight: {stack.TotalWeight}");
            
            // Trigger auto-refill if needed
            await CheckAndTriggerAutoRefill(stackId);
            
            return true;
        }

        public async Task<string> RequestRefill(string stackId, BigInteger additionalWeight, string reason)
        {
            var requestId = Guid.NewGuid().ToString("N")[..12];
            
            var refillRequest = new RefillRequest
            {
                RequestId = requestId,
                StackId = stackId,
                AdditionalWeight = additionalWeight,
                RefillReason = reason,
                RequestedAt = DateTime.UtcNow,
                IsProcessed = false
            };

            _refillRequests[requestId] = refillRequest;
            
            Console.WriteLine($"Refill request {requestId} created for stack {stackId}, weight: {additionalWeight}");
            
            // Process refill request
            await ProcessRefillRequest(requestId);
            
            return requestId;
        }

        private async Task ProcessRefillRequest(string requestId)
        {
            if (!_refillRequests.TryGetValue(requestId, out var request))
            {
                return;
            }

            if (!_tokenStacks.TryGetValue(request.StackId, out var stack))
            {
                request.ProcessingResult = "Stack not found";
                request.IsProcessed = true;
                return;
            }

            try
            {
                // Validate refill request against rules
                var context = new Dictionary<string, object>
                {
                    ["stack_weight"] = stack.TotalWeight,
                    ["stack_value"] = stack.CurrentValue,
                    ["additional_weight"] = request.AdditionalWeight,
                    ["max_cap"] = stack.MaxCap,
                    ["stack_level"] = stack.StackLevel
                };

                var ruleEvaluation = await _ruleBook.EvaluateTokenUsage(
                    stack.StackId, 
                    "REFILL", 
                    context
                );

                if (!ruleEvaluation)
                {
                    request.ProcessingResult = "Blocked by rule book";
                    request.IsProcessed = true;
                    return;
                }

                // Check global cap
                var newTotalValue = stack.CurrentValue + request.AdditionalWeight;
                if (newTotalValue > _globalMaxCap)
                {
                    request.ProcessingResult = "Exceeds global cap";
                    request.IsProcessed = true;
                    return;
                }

                // Check stack-specific cap
                if (newTotalValue > stack.MaxCap)
                {
                    // Auto-adjust max cap if reasonable
                    var capIncrease = newTotalValue / 10; // 10% increase
                    stack.MaxCap = newTotalValue + capIncrease;
                    Console.WriteLine($"Auto-adjusted max cap for stack {stack.StackId} to {stack.MaxCap}");
                }

                // Apply refill
                stack.CurrentValue = newTotalValue;
                stack.TotalWeight += request.AdditionalWeight;
                stack.LastRefill = DateTime.UtcNow;
                
                // Update stack metadata
                stack.StackMetadata["last_refill_amount"] = request.AdditionalWeight;
                stack.StackMetadata["last_refill_reason"] = request.RefillReason;
                stack.StackMetadata["total_refills"] = stack.StackMetadata.ContainsKey("total_refills") 
                    ? (int)stack.StackMetadata["total_refills"] + 1 
                    : 1;

                request.ProcessingResult = "Refill successful";
                request.IsProcessed = true;

                Console.WriteLine($"Refill successful for stack {stack.StackId}, new value: {stack.CurrentValue}");
            }
            catch (Exception ex)
            {
                request.ProcessingResult = $"Error: {ex.Message}";
                request.IsProcessed = true;
            }
        }

        private async Task CheckAndTriggerAutoRefill(string stackId)
        {
            if (!_tokenStacks.TryGetValue(stackId, out var stack))
            {
                return;
            }

            if (!stack.StackMetadata.ContainsKey("auto_refill_enabled") || 
                !(bool)stack.StackMetadata["auto_refill_enabled"])
            {
                return;
            }

            // Auto-refill if weight is critically low
            var criticalThreshold = stack.MaxCap / 10; // 10% of max cap
            if (stack.CurrentValue < criticalThreshold)
            {
                var refillAmount = stack.MaxCap / 5; // Refill to 20% of max cap
                await RequestRefill(stackId, refillAmount, "Auto-refill: Critical weight threshold");
            }
        }

        public async Task<bool> IncreaseMaxCap(string stackId, BigInteger newCap, string reason)
        {
            if (!_tokenStacks.TryGetValue(stackId, out var stack))
            {
                return false;
            }

            if (newCap <= stack.MaxCap)
            {
                return false; // New cap must be higher
            }

            if (newCap > _globalMaxCap)
            {
                Console.WriteLine($"Requested cap {newCap} exceeds global cap {_globalMaxCap}");
                return false;
            }

            var oldCap = stack.MaxCap;
            stack.MaxCap = newCap;
            
            // Update metadata
            stack.StackMetadata["last_cap_increase"] = newCap;
            stack.StackMetadata["last_cap_increase_reason"] = reason;
            stack.StackMetadata["last_cap_increase_amount"] = newCap - oldCap;

            Console.WriteLine($"Increased max cap for stack {stackId} from {oldCap} to {newCap}, reason: {reason}");
            return true;
        }

        public async Task<BigInteger> GetTotalStackedValue()
        {
            return _tokenStacks.Values
                .Where(s => s.IsActive && s.IsStaked)
                .Aggregate(BigInteger.Zero, (sum, stack) => sum + stack.CurrentValue);
        }

        public Task<List<TokenStack>> GetActiveStacks()
        {
            return Task.FromResult(_tokenStacks.Values.Where(stack => stack.IsActive).ToList());
        }

        public Task<TokenStack> GetStack(string stackId)
        {
            return _tokenStacks.TryGetValue(stackId, out var stack) ? Task.FromResult(stack) : Task.FromResult<TokenStack>(null!);
        }

        public async Task<bool> StakeStack(string stackId, string stakeKey)
        {
            Console.WriteLine($"=== BITCOIN NETWORK STAKE PARSING ===");
            Console.WriteLine($"Parsing CI Pipeline Object Token stake request");
            Console.WriteLine($"Network Type: Bitcoin_Network_Internal");
            Console.WriteLine($"Project Type: CI_Pipeline_Object_Token");
            Console.WriteLine($"Stack ID: {stackId}");
            Console.WriteLine($"Stake Key: {stakeKey ?? "NULL"}");
            
            // Validate and parse stack ID for CI Pipeline Object Token
            if (string.IsNullOrWhiteSpace(stackId))
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack ID is null, empty, or whitespace");
                Console.WriteLine($"Required: Non-empty string stack ID for CI Pipeline Object Token");
                Console.WriteLine($"Format: 'CI_PIPELINE_[timestamp]_[identifier]' or valid CI pipeline stack ID");
                return false;
            }

            // Validate and parse stake key for Bitcoin Network Internal
            if (string.IsNullOrWhiteSpace(stakeKey))
            {
                Console.WriteLine($"❌ PARSE ERROR: Stake key is null, empty, or whitespace");
                Console.WriteLine($"Required: Non-empty string stake key for Bitcoin Network Internal");
                Console.WriteLine($"Valid formats for Bitcoin Network Internal:");
                Console.WriteLine("  - 'BITCOIN_STAKE_[timestamp]_[identifier]'");
                Console.WriteLine("  - 'CI_PIPELINE_STAKE_[alphanumeric]'");
                Console.WriteLine("  - 'NETWORK_INTERNAL_STAKE_[hash]'");
                Console.WriteLine("  - Any non-empty string with minimum 3 characters");
                return false;
            }

            // Parse stake key format for Bitcoin Network Internal
            var stakeKeyParts = stakeKey.Split('_');
            if (stakeKeyParts.Length >= 3 && 
                (stakeKeyParts[0] == "BITCOIN" || stakeKeyParts[0] == "CI" || stakeKeyParts[0] == "NETWORK") && 
                stakeKeyParts[1] == "STAKE")
            {
                Console.WriteLine($"✅ PARSED: Bitcoin Network Internal stake key format detected");
                Console.WriteLine($"Prefix: {stakeKeyParts[0]}_{stakeKeyParts[1]}");
                if (stakeKeyParts.Length >= 3)
                {
                    Console.WriteLine($"Timestamp/Identifier: {stakeKeyParts[2]}");
                    if (stakeKeyParts.Length >= 4)
                    {
                        Console.WriteLine($"Additional data: {string.Join("_", stakeKeyParts.Skip(3))}");
                    }
                }
            }
            else if (stakeKey.StartsWith("BITCOIN_") || stakeKey.StartsWith("CI_") || stakeKey.StartsWith("NETWORK_"))
            {
                Console.WriteLine($"✅ PARSED: Bitcoin Network Internal simple stake key format detected");
                Console.WriteLine($"Format: {[string.Join("_", stakeKeyParts.Take(2))]}_[identifier]");
                Console.WriteLine($"Identifier: {string.Join("_", stakeKeyParts.Skip(2))}");
            }
            else
            {
                Console.WriteLine($"⚠️  PARSED: Custom Bitcoin Network Internal stake key format");
                Console.WriteLine($"Key length: {stakeKey.Length} characters");
                Console.WriteLine($"Contains numbers: {stakeKey.Any(char.IsDigit)}");
                Console.WriteLine($"Contains letters: {stakeKey.Any(char.IsLetter)}");
                Console.WriteLine($"Contains underscores: {stakeKey.Contains('_')}");
                Console.WriteLine($"Network compatibility: Checking for Bitcoin Network Internal compliance");
            }

            // Validate stake key length for Bitcoin Network Internal
            if (stakeKey.Length < 3)
            {
                Console.WriteLine($"❌ PARSE ERROR: Stake key too short ({stakeKey.Length} chars)");
                Console.WriteLine($"Minimum required: 3 characters for Bitcoin Network Internal");
                return false;
            }

            if (stakeKey.Length > 256)
            {
                Console.WriteLine($"❌ PARSE ERROR: Stake key too long ({stakeKey.Length} chars)");
                Console.WriteLine($"Maximum allowed: 256 characters for Bitcoin Network Internal");
                return false;
            }

            Console.WriteLine($"✅ PARSED: Bitcoin Network Internal stake key length valid ({stakeKey.Length} chars)");

            // Check if CI Pipeline Object Token stack exists
            if (!_tokenStacks.TryGetValue(stackId, out var stack))
            {
                Console.WriteLine($"❌ PARSE ERROR: CI Pipeline Object Token stack '{stackId}' not found in Bitcoin Network Internal");
                Console.WriteLine($"Available CI Pipeline Object Token stacks in Bitcoin Network Internal: {_tokenStacks.Count}");
                if (_tokenStacks.Count > 0)
                {
                    Console.WriteLine("Available CI Pipeline Object Token stack IDs:");
                    foreach (var id in _tokenStacks.Keys.Take(5))
                    {
                        var availableStack = _tokenStacks[id];
                        Console.WriteLine($"  - {id} (Network: {availableStack.NetworkType}, Project: {availableStack.ProjectType})");
                    }
                    if (_tokenStacks.Count > 5)
                    {
                        Console.WriteLine($"  ... and {_tokenStacks.Count - 5} more CI Pipeline Object Token stacks");
                    }
                }
                else
                {
                    Console.WriteLine("No CI Pipeline Object Token stacks currently exist in Bitcoin Network Internal");
                    Console.WriteLine("Create a CI Pipeline Object Token stack first before attempting to stake");
                }
                return false;
            }

            Console.WriteLine($"✅ PARSED: CI Pipeline Object Token stack found in Bitcoin Network Internal");
            Console.WriteLine($"CI Pipeline Object Token Stack details:");
            Console.WriteLine($"  - ID: {stack.StackId}");
            Console.WriteLine($"  - Owner: {stack.OwnerAddress}");
            Console.WriteLine($"  - Network Type: {stack.NetworkType}");
            Console.WriteLine($"  - Project Type: {stack.ProjectType}");
            Console.WriteLine($"  - Active: {stack.IsActive}");
            Console.WriteLine($"  - Currently Staked: {stack.IsStaked}");
            Console.WriteLine($"  - Token Count: {stack.TokenIds.Count}");
            Console.WriteLine($"  - Total Weight: {stack.TotalWeight}");
            Console.WriteLine($"  - Current Value: {stack.CurrentValue}");

            // Validate CI Pipeline Object Token stack state
            if (!stack.IsActive)
            {
                Console.WriteLine($"❌ PARSE ERROR: CI Pipeline Object Token stack is not active");
                Console.WriteLine($"CI Pipeline Object Token stack must have tokens and weight > 0 to be staked in Bitcoin Network Internal");
                Console.WriteLine($"Current token count: {stack.TokenIds.Count}");
                Console.WriteLine($"Current weight: {stack.TotalWeight}");
                return false;
            }

            if (stack.IsStaked)
            {
                Console.WriteLine($"❌ PARSE ERROR: CI Pipeline Object Token stack already staked in Bitcoin Network Internal");
                Console.WriteLine($"Current stake key: {stack.StakeKey}");
                Console.WriteLine($"CI Pipeline Object Token stack must be unstaked before re-staking in Bitcoin Network Internal");
                return false;
            }

            // Validate network type and project type
            if (stack.NetworkType != "Bitcoin_Network_Internal")
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack network type mismatch");
                Console.WriteLine($"Expected: Bitcoin_Network_Internal");
                Console.WriteLine($"Found: {stack.NetworkType}");
                return false;
            }

            if (stack.ProjectType != "CI_Pipeline_Object_Token")
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack project type mismatch");
                Console.WriteLine($"Expected: CI_Pipeline_Object_Token");
                Console.WriteLine($"Found: {stack.ProjectType}");
                return false;
            }

            // Parse and validate CI Pipeline Object Token stack metadata
            Console.WriteLine($"✅ PARSED: CI Pipeline Object Token stack metadata");
            Console.WriteLine($"Metadata entries: {stack.StackMetadata.Count}");
            foreach (var meta in stack.StackMetadata.Take(3))
            {
                Console.WriteLine($"  - {meta.Key}: {meta.Value}");
            }
            if (stack.StackMetadata.Count > 3)
            {
                Console.WriteLine($"  ... and {stack.StackMetadata.Count - 3} more entries");
            }

            // Execute staking operation in Bitcoin Network Internal
            Console.WriteLine($"✅ EXECUTING: Bitcoin Network Internal CI Pipeline Object Token staking operation...");
            var stakeTimestamp = DateTime.UtcNow;
            var stakeKeyHash = GenerateStakeKeyHash(stakeKey);
            
            stack.IsStaked = true;
            stack.StakeKey = stakeKey;
            stack.StackMetadata["stake_timestamp"] = stakeTimestamp;
            stack.StackMetadata["stake_key_hash"] = stakeKeyHash;
            stack.StackMetadata["stake_operation"] = "BITCOIN_NETWORK_STAKE_SUCCESS";
            stack.StackMetadata["stake_parsed_format"] = stakeKeyParts.Length >= 3 ? "BITCOIN_NETWORK_STANDARD" : "BITCOIN_NETWORK_CUSTOM";
            stack.StackMetadata["network_type"] = "Bitcoin_Network_Internal";
            stack.StackMetadata["project_type"] = "CI_Pipeline_Object_Token";

            Console.WriteLine($"✅ SUCCESS: CI Pipeline Object Token stack staked successfully in Bitcoin Network Internal");
            Console.WriteLine($"Bitcoin Network Internal execution details:");
            Console.WriteLine($"  - Stake timestamp: {stakeTimestamp}");
            Console.WriteLine($"  - Stake key hash: {stakeKeyHash}");
            Console.WriteLine($"  - Parsed format: {stack.StackMetadata["stake_parsed_format"]}");
            Console.WriteLine($"  - Network Type: {stack.NetworkType}");
            Console.WriteLine($"  - Project Type: {stack.ProjectType}");
            Console.WriteLine($"  - New stack status: Staked={stack.IsStaked}");
            Console.WriteLine($"  - Stack remains active: {stack.IsActive}");
            Console.WriteLine($"  - Bitcoin Network Internal compliance: VERIFIED");

            return true;
        }

        private string GenerateStakeKeyHash(string stakeKey)
        {
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                var keyBytes = System.Text.Encoding.UTF8.GetBytes(stakeKey);
                var hash = sha256.ComputeHash(keyBytes);
                return Convert.ToBase64String(hash);
            }
        }

        public async Task<bool> UnstakeStack(string stackId, string stakeKey)
        {
            Console.WriteLine($"=== UNSTAKE DATA PARSING ===");
            Console.WriteLine($"Parsing unstake request for stack: {stackId}");
            Console.WriteLine($"Parsing stake key: {stakeKey ?? "NULL"}");
            
            // Validate and parse stack ID
            if (string.IsNullOrWhiteSpace(stackId))
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack ID is null, empty, or whitespace");
                Console.WriteLine($"Required: Non-empty string stack ID");
                return false;
            }

            // Validate and parse stake key
            if (string.IsNullOrWhiteSpace(stakeKey))
            {
                Console.WriteLine($"❌ PARSE ERROR: Stake key is null, empty, or whitespace");
                Console.WriteLine($"Required: Original stake key used for staking");
                return false;
            }

            // Check if stack exists
            if (!_tokenStacks.TryGetValue(stackId, out var stack))
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack '{stackId}' not found in system");
                Console.WriteLine($"Available stacks: {_tokenStacks.Count}");
                if (_tokenStacks.Count > 0)
                {
                    Console.WriteLine("Available stack IDs:");
                    foreach (var id in _tokenStacks.Keys.Take(5))
                    {
                        Console.WriteLine($"  - {id}");
                    }
                }
                return false;
            }

            Console.WriteLine($"✅ PARSED: Stack found in system");
            Console.WriteLine($"Stack details:");
            Console.WriteLine($"  - ID: {stack.StackId}");
            Console.WriteLine($"  - Active: {stack.IsActive}");
            Console.WriteLine($"  - Currently Staked: {stack.IsStaked}");
            Console.WriteLine($"  - Stored Stake Key: {stack.StakeKey ?? "NONE"}");

            // Parse and compare stake keys
            var providedKeyHash = GenerateStakeKeyHash(stakeKey);
            var storedKeyHash = stack.StakeKey != null ? GenerateStakeKeyHash(stack.StakeKey) : "NONE";
            
            Console.WriteLine($"✅ PARSED: Stake key comparison");
            Console.WriteLine($"  - Provided key: {stakeKey}");
            Console.WriteLine($"  - Provided key hash: {providedKeyHash}");
            Console.WriteLine($"  - Stored key: {stack.StakeKey}");
            Console.WriteLine($"  - Stored key hash: {storedKeyHash}");

            if (stack.StakeKey != stakeKey)
            {
                Console.WriteLine($"❌ PARSE ERROR: Stake key mismatch");
                Console.WriteLine($"Stack can only be unstaked with the exact original stake key");
                Console.WriteLine($"Expected: '{stack.StakeKey}'");
                Console.WriteLine($"Provided: '{stakeKey}'");
                Console.WriteLine($"Key match: {string.Equals(stack.StakeKey, stakeKey, StringComparison.Ordinal)}");
                return false;
            }

            if (!stack.IsStaked)
            {
                Console.WriteLine($"❌ PARSE ERROR: Stack is not currently staked");
                Console.WriteLine($"Stack must be staked before it can be unstaked");
                Console.WriteLine($"Current staking status: {stack.IsStaked}");
                return false;
            }

            // Parse staking metadata
            Console.WriteLine($"✅ PARSED: Staking metadata");
            if (stack.StackMetadata.ContainsKey("stake_timestamp"))
            {
                Console.WriteLine($"  - Stake timestamp: {stack.StackMetadata["stake_timestamp"]}");
            }
            if (stack.StackMetadata.ContainsKey("stake_key_hash"))
            {
                Console.WriteLine($"  - Original stake hash: {stack.StackMetadata["stake_key_hash"]}");
            }
            if (stack.StackMetadata.ContainsKey("stake_parsed_format"))
            {
                Console.WriteLine($"  - Original format: {stack.StackMetadata["stake_parsed_format"]}");
            }

            // Execute unstaking operation
            Console.WriteLine($"✅ EXECUTING: Unstaking operation...");
            var unstakeTimestamp = DateTime.UtcNow;
            
            stack.IsStaked = false;
            stack.StackMetadata["unstake_timestamp"] = unstakeTimestamp;
            stack.StackMetadata["unstake_operation"] = "UNSTAKE_SUCCESS";
            stack.StackMetadata["previous_stake_key"] = stakeKey;
            stack.StackMetadata["unstake_key_hash"] = providedKeyHash;

            Console.WriteLine($"✅ SUCCESS: Stack unstaked successfully");
            Console.WriteLine($"Execution details:");
            Console.WriteLine($"  - Unstake timestamp: {unstakeTimestamp}");
            Console.WriteLine($"  - Previous stake key: {stakeKey}");
            Console.WriteLine($"  - New stack status: Staked={stack.IsStaked}");
            Console.WriteLine($"  - Stack remains active: {stack.IsActive}");
            Console.WriteLine($"  - Tokens preserved: {stack.TokenIds.Count}");
            Console.WriteLine($"  - Weight preserved: {stack.TotalWeight}");
            
            return true;
        }

        public Task<List<RefillRequest>> GetPendingRefillRequests()
        {
            return Task.FromResult(_refillRequests.Values.Where(request => !request.IsProcessed).ToList());
        }

        public void AddComputeElement(ComputeElement element)
        {
            _computeElements[element.ElementId] = element;
            Console.WriteLine($"Added compute element: {element.ElementId} (Weight: {element.ProcessingWeight})");
        }

        public void DisplayAllStacks()
        {
            Console.WriteLine("\n=== ALL STACKS STATUS ===");
            Console.WriteLine($"Total stacks: {_tokenStacks.Count}");
            
            foreach (var stack in _tokenStacks.Values)
            {
                Console.WriteLine($"\n--- Stack: {stack.StackId} ---");
                Console.WriteLine($"Owner: {stack.OwnerAddress}");
                Console.WriteLine($"Active: {stack.IsActive}");
                Console.WriteLine($"Staked: {stack.IsStaked}");
                Console.WriteLine($"Stake Key: {(string.IsNullOrEmpty(stack.StakeKey) ? "None" : stack.StakeKey)}");
                Console.WriteLine($"Total Weight: {stack.TotalWeight}");
                Console.WriteLine($"Current Value: {stack.CurrentValue}");
                Console.WriteLine($"Max Cap: {stack.MaxCap}");
                Console.WriteLine($"Stack Level: {stack.StackLevel}");
                Console.WriteLine($"Token Count: {stack.TokenIds.Count}");
                Console.WriteLine($"Tokens: {string.Join(", ", stack.TokenIds)}");
                Console.WriteLine($"Created: {stack.CreatedAt}");
                Console.WriteLine($"Last Refill: {stack.LastRefill}");
                
                if (stack.StackMetadata.Count > 0)
                {
                    Console.WriteLine("Metadata:");
                    foreach (var meta in stack.StackMetadata)
                    {
                        Console.WriteLine($"  {meta.Key}: {meta.Value}");
                    }
                }
            }
            Console.WriteLine("=== END STACKS STATUS ===\n");
        }

        public async Task<string> GenerateMachineBasedStakeKey(string stackId)
        {
            var metadata = await _metadataExtractor.ExtractMachineMetadata();
            var stakeKey = await _metadataExtractor.GenerateMachineBasedStakeKey("BITCOIN_STAKE");
            
            Console.WriteLine($"=== BITCOIN NETWORK INTERNAL MACHINE-BASED STAKE KEY GENERATION ===");
            Console.WriteLine($"CI Pipeline Object Token Stack ID: {stackId}");
            Console.WriteLine($"Network Type: Bitcoin_Network_Internal");
            Console.WriteLine($"Project Type: CI_Pipeline_Object_Token");
            Console.WriteLine($"Machine ID: {metadata.MachineId}");
            Console.WriteLine($"Processor ID: {metadata.ProcessorId}");
            Console.WriteLine($"Computer Name: {metadata.ComputerName}");
            Console.WriteLine($"User Name: {metadata.UserName}");
            Console.WriteLine($"Generated Bitcoin Network Internal Stake Key: {stakeKey}");
            Console.WriteLine($"Hardware Hash: {metadata.HardwareHash}");
            Console.WriteLine($"Software Hash: {metadata.SoftwareHash}");
            Console.WriteLine($"GPU Support: {metadata.AdditionalMetadata["gpu_info"]}");
            Console.WriteLine($"Vulkan Support: {metadata.AdditionalMetadata["vulkan_support"]}");
            Console.WriteLine($"OpenCL Support: {metadata.AdditionalMetadata["opencl_support"]}");
            Console.WriteLine("=== END BITCOIN NETWORK INTERNAL KEY GENERATION ===");
            
            return stakeKey;
        }

        public async Task<string> GenerateUserBasedStakeKey(string stackId)
        {
            var metadata = await _metadataExtractor.ExtractMachineMetadata();
            var stakeKey = await _metadataExtractor.GenerateUserBasedStakeKey("CI_PIPELINE_STAKE");
            
            Console.WriteLine($"=== BITCOIN NETWORK INTERNAL USER-BASED STAKE KEY GENERATION ===");
            Console.WriteLine($"CI Pipeline Object Token Stack ID: {stackId}");
            Console.WriteLine($"Network Type: Bitcoin_Network_Internal");
            Console.WriteLine($"Project Type: CI_Pipeline_Object_Token");
            Console.WriteLine($"User Name: {metadata.UserName}");
            Console.WriteLine($"Computer Name: {metadata.ComputerName}");
            Console.WriteLine($"Domain: {metadata.DomainName}");
            Console.WriteLine($"Generated Bitcoin Network Internal Stake Key: {stakeKey}");
            Console.WriteLine("=== END BITCOIN NETWORK INTERNAL KEY GENERATION ===");
            
            return stakeKey;
        }

        public async Task<string> GenerateTimeBasedStakeKey(string stackId)
        {
            var metadata = await _metadataExtractor.ExtractMachineMetadata();
            var stakeKey = await _metadataExtractor.GenerateTimeBasedStakeKey("NETWORK_INTERNAL_STAKE");
            
            Console.WriteLine($"=== BITCOIN NETWORK INTERNAL TIME-BASED STAKE KEY GENERATION ===");
            Console.WriteLine($"CI Pipeline Object Token Stack ID: {stackId}");
            Console.WriteLine($"Network Type: Bitcoin_Network_Internal");
            Console.WriteLine($"Project Type: CI_Pipeline_Object_Token");
            Console.WriteLine($"Generated At: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
            Console.WriteLine($"Machine ID: {metadata.MachineId.Substring(0, 8)}");
            Console.WriteLine($"Generated Bitcoin Network Internal Stake Key: {stakeKey}");
            Console.WriteLine("=== END BITCOIN NETWORK INTERNAL KEY GENERATION ===");
            
            return stakeKey;
        }

        public async Task DisplayMachineMetadata()
        {
            try
            {
                var metadata = await _metadataExtractor.ExtractMachineMetadata();
                _metadataExtractor.DisplayMachineMetadata(metadata);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error displaying machine metadata: {ex.Message}");
            }
        }

        public Task<List<ComputeElement>> GetAvailableComputeElements()
        {
            return Task.FromResult(_computeElements.Values.Where(element => element.IsActive).ToList());
        }

        public Task<Dictionary<string, object>> GetStackStatistics()
        {
            var activeStacks = _tokenStacks.Values.Count(stack => stack.IsActive);
            var totalStackedValue = _tokenStacks.Values.Where(stack => stack.IsActive).Aggregate(BigInteger.Zero, (sum, stack) => sum + stack.CurrentValue);
            var averageStackValue = activeStacks > 0 ? totalStackedValue / activeStacks : BigInteger.Zero;
            var maxStackValue = _tokenStacks.Values.Where(stack => stack.IsActive).DefaultIfEmpty().Max(stack => stack?.CurrentValue ?? BigInteger.Zero);
            var pendingRefills = _refillRequests.Values.Count(request => !request.IsProcessed);
            var totalCap = _globalMaxCap;
            var usedCap = totalStackedValue;
            var capUtilization = totalCap > 0 ? (double)usedCap / (double)totalCap * 100 : 0;

            return Task.FromResult(new Dictionary<string, object>
            {
                ["total_active_stacks"] = activeStacks,
                ["total_stacked_value"] = totalStackedValue.ToString(),
                ["average_stack_value"] = averageStackValue.ToString(),
                ["max_stack_value"] = maxStackValue.ToString(),
                ["pending_refill_requests"] = pendingRefills,
                ["cap_utilization_percent"] = capUtilization.ToString("F2")
            });
        }

        public void Dispose()
        {
            _tokenStacks.Clear();
            _computeElements.Clear();
            _refillRequests.Clear();
        }
    }
}
