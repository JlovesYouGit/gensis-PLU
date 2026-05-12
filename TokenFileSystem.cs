using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class TokenFile
    {
        public string TokenId { get; set; }
        public string FileName { get; set; }
        public string TokenType { get; set; }
        public string ChainOrder { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUsed { get; set; }
        public bool IsPersistent { get; set; }
        public string CodexLogic { get; set; }
        public Dictionary<string, object> TokenMetadata { get; set; }
        public string GPUCopyTokenData { get; set; }
    }

    public class ChainOrder
    {
        public string OrderId { get; set; }
        public List<string> TokenSequence { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; }
        public string ExecutionLogic { get; set; }
    }

    public class CodexLogic
    {
        public string LogicId { get; set; }
        public string LogicType { get; set; }
        public string Condition { get; set; }
        public string Action { get; set; }
        public Dictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();
        public bool IsAutoExecutable { get; set; }
    }

    public class TokenFileSystem
    {
        private readonly string _tokenDirectory;
        private readonly ConcurrentDictionary<string, TokenFile> _ramTokenCache;
        private readonly ConcurrentDictionary<string, ChainOrder> _chainOrders;
        private readonly ConcurrentDictionary<string, CodexLogic> _codexLogic;
        private readonly ObjectPuller _objectPuller;
        private readonly List<string> _executionChain;
        private readonly RuleBook _ruleBook;

        public TokenFileSystem(ObjectPuller objectPuller)
        {
            _tokenDirectory = Path.Combine(Directory.GetCurrentDirectory(), "tokens");
            _ramTokenCache = new ConcurrentDictionary<string, TokenFile>();
            _chainOrders = new ConcurrentDictionary<string, ChainOrder>();
            _codexLogic = new ConcurrentDictionary<string, CodexLogic>();
            _objectPuller = objectPuller;
            _executionChain = new List<string>();
            _ruleBook = new RuleBook(this, objectPuller);
            
            InitializeTokenDirectory();
            LoadExistingTokens();
        }

        private void InitializeTokenDirectory()
        {
            if (!Directory.Exists(_tokenDirectory))
            {
                Directory.CreateDirectory(_tokenDirectory);
            }
        }

        private void LoadExistingTokens()
        {
            try
            {
                var tokenFiles = Directory.GetFiles(_tokenDirectory, "*.token");
                
                foreach (var filePath in tokenFiles)
                {
                    var tokenContent = File.ReadAllText(filePath);
                    var tokenFile = JsonSerializer.Deserialize<TokenFile>(tokenContent);
                    
                    if (tokenFile != null)
                    {
                        _ramTokenCache[tokenFile.TokenId] = tokenFile;
                        Console.WriteLine($"Loaded token from file: {tokenFile.FileName}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading existing tokens: {ex.Message}");
            }
        }

        public async Task<string> SaveTokenToFile(GPUCopyToken gpuToken, string tokenType = "GPU_COPY", bool persistent = true)
        {
            var tokenId = gpuToken.TokenId;
            var fileName = $"{tokenId}.token";
            var filePath = Path.Combine(_tokenDirectory, fileName);

            var tokenFile = new TokenFile
            {
                TokenId = tokenId,
                FileName = fileName,
                TokenType = tokenType,
                ChainOrder = GenerateChainOrder(),
                CreatedAt = DateTime.UtcNow,
                LastUsed = DateTime.UtcNow,
                IsPersistent = persistent,
                CodexLogic = GenerateCodexLogic(),
                TokenMetadata = new Dictionary<string, object>
                {
                    ["GPUId"] = gpuToken.GPUId,
                    ["SourceObjectId"] = gpuToken.SourceObjectId,
                    ["SizeBytes"] = gpuToken.SizeBytes,
                    ["IsTotalityInternal"] = gpuToken.IsTotalityInternal,
                    ["ExpiresAt"] = gpuToken.ExpiresAt
                },
                GPUCopyTokenData = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(gpuToken))
            };

            // Store in RAM cache
            _ramTokenCache[tokenId] = tokenFile;

            // Write to file (only if persistent)
            if (persistent)
            {
                var jsonContent = JsonSerializer.Serialize(tokenFile, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(filePath, jsonContent);
            }

            Console.WriteLine($"Token saved: {fileName} (Type: {tokenType}, Persistent: {persistent})");
            return tokenId;
        }

        private string GenerateChainOrder()
        {
            var orderId = Guid.NewGuid().ToString("N")[..8];
            var chainOrder = new ChainOrder
            {
                OrderId = orderId,
                TokenSequence = new List<string>(),
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
                ExecutionLogic = "AUTO_EXECUTE"
            };

            _chainOrders[orderId] = chainOrder;
            return orderId;
        }

        private string GenerateCodexLogic()
        {
            var logicId = Guid.NewGuid().ToString("N")[..8];
            var codexLogic = new CodexLogic
            {
                LogicId = logicId,
                LogicType = "CONDITIONAL_EXECUTION",
                Condition = "TOKEN_VALID && GPU_AVAILABLE",
                Action = "AUTO_PULL_DATA",
                Parameters = new Dictionary<string, object>
                {
                    ["retry_count"] = 3,
                    ["timeout_ms"] = 5000,
                    ["auto_cleanup"] = true
                },
                IsAutoExecutable = true
            };

            _codexLogic[logicId] = codexLogic;
            return logicId;
        }

        public async Task<TokenFile> GetTokenFromRAM(string tokenId)
        {
            if (_ramTokenCache.TryGetValue(tokenId, out var tokenFile))
            {
                tokenFile.LastUsed = DateTime.UtcNow;
                return tokenFile;
            }
            return null;
        }

        public async Task<List<TokenFile>> GetTokensByChainOrder(string chainOrderId)
        {
            if (_chainOrders.TryGetValue(chainOrderId, out var chainOrder))
            {
                var tokens = new List<TokenFile>();
                
                foreach (var tokenId in chainOrder.TokenSequence)
                {
                    if (_ramTokenCache.TryGetValue(tokenId, out var token))
                    {
                        tokens.Add(token);
                    }
                }
                
                return tokens;
            }
            return new List<TokenFile>();
        }

        public async Task<bool> ExecuteCodexLogic(string tokenId)
        {
            var tokenFile = await GetTokenFromRAM(tokenId);
            if (tokenFile == null) return false;

            if (!_codexLogic.TryGetValue(tokenFile.CodexLogic, out var codex))
            {
                return false;
            }

            if (!codex.IsAutoExecutable)
            {
                return false;
            }

            try
            {
                // Parse GPU copy token from stored data
                var gpuTokenData = Convert.FromBase64String(tokenFile.GPUCopyTokenData);
                var gpuToken = JsonSerializer.Deserialize<GPUCopyToken>(gpuTokenData);

                // Create context for rule evaluation
                var context = new Dictionary<string, object>
                {
                    ["gpu_available"] = !string.IsNullOrEmpty(gpuToken.GPUId),
                    ["token_value"] = gpuToken.SizeBytes,
                    ["data_size"] = gpuToken.SizeBytes,
                    ["is_totality_internal"] = gpuToken.IsTotalityInternal,
                    ["system_load"] = GetSystemLoad(),
                    ["has_chain_dependencies"] = !string.IsNullOrEmpty(tokenFile.ChainOrder)
                };

                // Evaluate rule book before execution
                var ruleEvaluation = await _ruleBook.EvaluateTokenUsage(tokenId, "AUTO_EXECUTE", context);
                if (!ruleEvaluation)
                {
                    Console.WriteLine($"Rule book blocked execution for token {tokenId}");
                    return false;
                }

                // Validate condition
                var conditionMet = await EvaluateCodexCondition(codex.Condition, gpuToken);
                if (!conditionMet)
                {
                    Console.WriteLine($"Codex condition not met for token {tokenId}");
                    return false;
                }

                // Execute action
                var result = await ExecuteCodexAction(codex.Action, gpuToken, codex.Parameters);
                
                Console.WriteLine($"Codex logic executed for token {tokenId}: {result}");
                return result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error executing codex logic for token {tokenId}: {ex.Message}");
                return false;
            }
        }

        private int GetSystemLoad()
        {
            // Simulate system load calculation
            var random = new Random();
            return random.Next(20, 90);
        }

        private async Task<bool> EvaluateCodexCondition(string condition, GPUCopyToken gpuToken)
        {
            // Simple condition evaluation
            if (condition.Contains("TOKEN_VALID"))
            {
                return await _objectPuller.ValidateCopyToken(gpuToken.TokenId);
            }
            
            if (condition.Contains("GPU_AVAILABLE"))
            {
                return gpuToken != null && !string.IsNullOrEmpty(gpuToken.GPUId);
            }

            return true;
        }

        private async Task<bool> ExecuteCodexAction(string action, GPUCopyToken gpuToken, Dictionary<string, object> parameters)
        {
            switch (action)
            {
                case "AUTO_PULL_DATA":
                    try
                    {
                        var retryCount = parameters?.ContainsKey("retry_count") == true ? (int)parameters["retry_count"] : 3;
                        
                        for (int i = 0; i < retryCount; i++)
                        {
                            var data = gpuToken.IsTotalityInternal 
                                ? await _objectPuller.PullFromToken(gpuToken.TokenId, gpuToken.InternalKey)
                                : await _objectPuller.PullFromToken(gpuToken.TokenId);
                            
                            if (data != null)
                            {
                                Console.WriteLine($"Auto-pulled {data.Length} bytes from token {gpuToken.TokenId}");
                                
                                // Auto cleanup if enabled
                                if (parameters?.ContainsKey("auto_cleanup") == true && (bool)parameters["auto_cleanup"])
                                {
                                    await CleanupTokenAfterUse(gpuToken.TokenId);
                                }
                                
                                return true;
                            }
                            
                            await Task.Delay(1000); // Wait before retry
                        }
                        
                        return false;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Auto-pull failed: {ex.Message}");
                        return false;
                    }
                    
                default:
                    return false;
            }
        }

        private async Task CleanupTokenAfterUse(string tokenId)
        {
            // Remove from RAM cache
            _ramTokenCache.TryRemove(tokenId, out _);
            
            // Remove file if not persistent
            var filePath = Path.Combine(_tokenDirectory, $"{tokenId}.token");
            if (File.Exists(filePath))
            {
                try
                {
                    File.Delete(filePath);
                    Console.WriteLine($"Cleaned up token file: {tokenId}.token");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error cleaning up token file: {ex.Message}");
                }
            }
        }

        public async Task<List<string>> ExecuteChainOrder(string chainOrderId)
        {
            var results = new List<string>();
            
            if (!_chainOrders.TryGetValue(chainOrderId, out var chainOrder))
            {
                return results;
            }

            foreach (var tokenId in chainOrder.TokenSequence)
            {
                var success = await ExecuteCodexLogic(tokenId);
                results.Add($"{tokenId}:{success}");
            }

            return results;
        }

        public async Task AddTokenToChain(string chainOrderId, string tokenId)
        {
            if (_chainOrders.TryGetValue(chainOrderId, out var chainOrder))
            {
                lock (chainOrder.TokenSequence)
                {
                    if (!chainOrder.TokenSequence.Contains(tokenId))
                    {
                        chainOrder.TokenSequence.Add(tokenId);
                    }
                }
            }
        }

        public async Task<List<TokenFile>> GetAllTokensInRAM()
        {
            return _ramTokenCache.Values.ToList();
        }

        public async Task<List<ChainOrder>> GetAllChainOrders()
        {
            return _chainOrders.Values.ToList();
        }

        public async Task<bool> AutoExecuteAllTokens()
        {
            var allTokens = await GetAllTokensInRAM();
            var successCount = 0;
            
            foreach (var token in allTokens)
            {
                if (await ExecuteCodexLogic(token.TokenId))
                {
                    successCount++;
                }
            }
            
            Console.WriteLine($"Auto-executed {successCount}/{allTokens.Count} tokens");
            return successCount == allTokens.Count;
        }

        public void ClearRAMCache()
        {
            _ramTokenCache.Clear();
            Console.WriteLine("RAM token cache cleared");
        }

        public void Dispose()
        {
            _ramTokenCache.Clear();
            _chainOrders.Clear();
            _codexLogic.Clear();
        }
    }
}
