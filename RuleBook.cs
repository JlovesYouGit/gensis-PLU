using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class TokenRule
    {
        public string RuleId { get; set; }
        public string RuleName { get; set; }
        public string RuleType { get; set; }
        public string Condition { get; set; }
        public string Action { get; set; }
        public bool IsPreventive { get; set; }
        public int Priority { get; set; }
        public DateTime CreatedAt { get; set; }
        public Dictionary<string, object> Parameters { get; set; }
    }

    public class TokenUsageRecord
    {
        public string TokenId { get; set; }
        public DateTime UsedAt { get; set; }
        public string UsageType { get; set; } = string.Empty;
        public bool WasSuccessful { get; set; }
        public string Reason { get; set; } = string.Empty;
        public int UsageCount { get; set; }
    }

    public class RuleBook
    {
        private readonly ConcurrentDictionary<string, TokenRule> _rules;
        private readonly ConcurrentDictionary<string, TokenUsageRecord> _usageRecords;
        private readonly TokenFileSystem _tokenFileSystem;
        private readonly ObjectPuller _objectPuller;

        public RuleBook(TokenFileSystem tokenFileSystem, ObjectPuller objectPuller)
        {
            _rules = new ConcurrentDictionary<string, TokenRule>();
            _usageRecords = new ConcurrentDictionary<string, TokenUsageRecord>();
            _tokenFileSystem = tokenFileSystem;
            _objectPuller = objectPuller;
            
            InitializeDefaultRules();
        }

        private void InitializeDefaultRules()
        {
            // Rule: Don't waste tokens on invalid GPU states
            AddRule(new TokenRule
            {
                RuleId = "NO_WASTE_GPU_UNAVAILABLE",
                RuleName = "Prevent Token Waste on GPU Unavailability",
                RuleType = "PREVENTION",
                Condition = "GPU_NOT_AVAILABLE",
                Action = "BLOCK_EXECUTION",
                IsPreventive = true,
                Priority = 1,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["require_gpu_available"] = true,
                    ["fallback_to_queue"] = true
                }
            });

            // Rule: Don't diminish tokens with repeated failures
            AddRule(new TokenRule
            {
                RuleId = "NO_DIMINISH_REPEATED_FAILURES",
                RuleName = "Prevent Token Diminishment on Repeated Failures",
                RuleType = "PREVENTION",
                Condition = "REPEATED_FAILURES > 3",
                Action = "SUSPEND_TOKEN",
                IsPreventive = true,
                Priority = 2,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["max_failures"] = 3,
                    ["suspension_duration_minutes"] = 30
                }
            });

            // Rule: Preserve tokens with high value
            AddRule(new TokenRule
            {
                RuleId = "PRESERVE_HIGH_VALUE_TOKENS",
                RuleName = "Preserve High Value Tokens",
                RuleType = "PRESERVATION",
                Condition = "TOKEN_VALUE > 1000",
                Action = "REQUIRE_CONFIRMATION",
                IsPreventive = true,
                Priority = 3,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["value_threshold"] = 1000,
                    ["require_manual_approval"] = true
                }
            });

            // Rule: Don't waste tokens on small data pulls
            AddRule(new TokenRule
            {
                RuleId = "NO_WASTE_SMALL_DATA",
                RuleName = "Prevent Token Waste on Small Data",
                RuleType = "OPTIMIZATION",
                Condition = "DATA_SIZE < 64",
                Action = "BATCH_REQUESTS",
                IsPreventive = false,
                Priority = 4,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["min_batch_size"] = 64,
                    ["batch_timeout_seconds"] = 30
                }
            });

            // Rule: Preserve totality internal tokens
            AddRule(new TokenRule
            {
                RuleId = "PRESERVE_TOTALITY_INTERNAL",
                RuleName = "Preserve Totality Internal Tokens",
                RuleType = "PRESERVATION",
                Condition = "IS_TOTALITY_INTERNAL = true",
                Action = "REQUIRE_SPECIAL_HANDLING",
                IsPreventive = true,
                Priority = 5,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["require_internal_key"] = true,
                    ["single_use_only"] = false
                }
            });

            // Rule: Don't diminish tokens during high load
            AddRule(new TokenRule
            {
                RuleId = "NO_DIMINISH_HIGH_LOAD",
                RuleName = "Prevent Token Diminishment During High Load",
                RuleType = "LOAD_MANAGEMENT",
                Condition = "SYSTEM_LOAD > 80%",
                Action = "QUEUE_EXECUTION",
                IsPreventive = true,
                Priority = 6,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["load_threshold"] = 80,
                    ["queue_timeout_minutes"] = 15
                }
            });

            // Rule: Preserve tokens with chain dependencies
            AddRule(new TokenRule
            {
                RuleId = "PRESERVE_CHAIN_DEPENDENCIES",
                RuleName = "Preserve Tokens with Chain Dependencies",
                RuleType = "CHAIN_MANAGEMENT",
                Condition = "HAS_CHAIN_DEPENDENCIES = true",
                Action = "EXECUTE_CHAIN_ORDER",
                IsPreventive = false,
                Priority = 7,
                CreatedAt = DateTime.UtcNow,
                Parameters = new Dictionary<string, object>
                {
                    ["require_chain_completion"] = true,
                    ["preserve_order"] = true
                }
            });
        }

        public void AddRule(TokenRule rule)
        {
            _rules[rule.RuleId] = rule;
            Console.WriteLine($"Rule added: {rule.RuleName} (Priority: {rule.Priority})");
        }

        public async Task<bool> EvaluateTokenUsage(string tokenId, string usageType, Dictionary<string, object> context)
        {
            var applicableRules = _rules.Values
                .Where(r => IsRuleApplicable(r, tokenId, usageType, context))
                .OrderBy(r => r.Priority)
                .ToList();

            foreach (var rule in applicableRules)
            {
                var evaluationResult = await EvaluateRule(rule, tokenId, usageType, context);
                
                if (rule.IsPreventive && !evaluationResult)
                {
                    Console.WriteLine($"Rule '{rule.RuleName}' blocked token usage: {tokenId}");
                    await RecordUsage(tokenId, usageType, false, $"Blocked by rule: {rule.RuleName}");
                    return false;
                }
            }

            await RecordUsage(tokenId, usageType, true, "Allowed by rule book");
            return true;
        }

        private bool IsRuleApplicable(TokenRule rule, string tokenId, string usageType, Dictionary<string, object> context)
        {
            switch (rule.Condition)
            {
                case "GPU_NOT_AVAILABLE":
                    return !context.ContainsKey("gpu_available") || !(bool)context["gpu_available"];
                
                case "REPEATED_FAILURES > 3":
                    var failures = GetTokenFailureCount(tokenId);
                    return failures > 3;
                
                case "TOKEN_VALUE > 1000":
                    return context.ContainsKey("token_value") && 
                           Convert.ToInt32(context["token_value"]) > 1000;
                
                case "DATA_SIZE < 64":
                    return context.ContainsKey("data_size") && 
                           Convert.ToInt32(context["data_size"]) < 64;
                
                case "IS_TOTALITY_INTERNAL = true":
                    return context.ContainsKey("is_totality_internal") && 
                           (bool)context["is_totality_internal"];
                
                case "SYSTEM_LOAD > 80%":
                    return context.ContainsKey("system_load") && 
                           Convert.ToInt32(context["system_load"]) > 80;
                
                case "HAS_CHAIN_DEPENDENCIES = true":
                    return context.ContainsKey("has_chain_dependencies") && 
                           (bool)context["has_chain_dependencies"];
                
                default:
                    return false;
            }
        }

        private async Task<bool> EvaluateRule(TokenRule rule, string tokenId, string usageType, Dictionary<string, object> context)
        {
            switch (rule.Action)
            {
                case "BLOCK_EXECUTION":
                    return false;
                
                case "SUSPEND_TOKEN":
                    await SuspendToken(tokenId, rule.Parameters);
                    return false;
                
                case "REQUIRE_CONFIRMATION":
                    return await RequireConfirmation(tokenId, rule.Parameters);
                
                case "BATCH_REQUESTS":
                    return await BatchRequests(tokenId, rule.Parameters);
                
                case "REQUIRE_SPECIAL_HANDLING":
                    return await RequireSpecialHandling(tokenId, rule.Parameters);
                
                case "QUEUE_EXECUTION":
                    return await QueueExecution(tokenId, rule.Parameters);
                
                case "EXECUTE_CHAIN_ORDER":
                    return await ExecuteChainOrder(tokenId, rule.Parameters);
                
                default:
                    return true;
            }
        }

        private int GetTokenFailureCount(string tokenId)
        {
            return _usageRecords.Values
                .Where(r => r.TokenId == tokenId && !r.WasSuccessful)
                .Sum(r => r.UsageCount);
        }

        private Task SuspendToken(string tokenId, Dictionary<string, object> parameters)
        {
            var suspensionMinutes = parameters.ContainsKey("suspension_duration_minutes") 
                ? (int)parameters["suspension_duration_minutes"] 
                : 30;

            Console.WriteLine($"Token {tokenId} suspended for {suspensionMinutes} minutes due to repeated failures");
            
            // Implementation would add token to suspended list with expiration
            return Task.CompletedTask;
        }

        private Task<bool> RequireConfirmation(string tokenId, Dictionary<string, object> parameters)
        {
            if (parameters.ContainsKey("require_manual_approval") && (bool)parameters["require_manual_approval"])
            {
                Console.WriteLine($"Token {tokenId} requires manual confirmation for usage");
                return Task.FromResult(false); // Block until manual approval
            }
            return Task.FromResult(true);
        }

        private Task<bool> BatchRequests(string tokenId, Dictionary<string, object> parameters)
        {
            var minBatchSize = parameters.ContainsKey("min_batch_size") 
                ? (int)parameters["min_batch_size"] 
                : 64;

            Console.WriteLine($"Token {tokenId} queued for batching (min size: {minBatchSize})");
            return Task.FromResult(true); // Allow but mark for batching
        }

        private Task<bool> RequireSpecialHandling(string tokenId, Dictionary<string, object> parameters)
        {
            if (parameters.ContainsKey("require_internal_key") && (bool)parameters["require_internal_key"])
            {
                Console.WriteLine($"Token {tokenId} requires special handling (internal key needed)");
                return Task.FromResult(true); // Allow but with special handling
            }
            return Task.FromResult(true);
        }

        private Task<bool> QueueExecution(string tokenId, Dictionary<string, object> parameters)
        {
            var queueTimeout = parameters.ContainsKey("queue_timeout_minutes") 
                ? (int)parameters["queue_timeout_minutes"] 
                : 15;

            Console.WriteLine($"Token {tokenId} queued for execution (timeout: {queueTimeout} minutes)");
            return Task.FromResult(true); // Allow but queue for later execution
        }

        private Task<bool> ExecuteChainOrder(string tokenId, Dictionary<string, object> parameters)
        {
            if (parameters.ContainsKey("require_chain_completion") && (bool)parameters["require_chain_completion"])
            {
                Console.WriteLine($"Token {tokenId} will be executed as part of chain order");
                return Task.FromResult(true); // Allow as part of chain
            }
            return Task.FromResult(true);
        }

        private Task RecordUsage(string tokenId, string usageType, bool wasSuccessful, string reason)
        {
            var record = _usageRecords.GetOrAdd(tokenId, new TokenUsageRecord
            {
                TokenId = tokenId,
                UsageCount = 0
            });

            record.UsedAt = DateTime.UtcNow;
            record.UsageType = usageType;
            record.WasSuccessful = wasSuccessful;
            record.Reason = reason;
            record.UsageCount++;

            Console.WriteLine($"Token usage recorded: {tokenId} - {usageType} - {wasSuccessful} - {reason}");
            return Task.CompletedTask;
        }

        public async Task<List<TokenRule>> GetApplicableRules(string tokenId, string usageType, Dictionary<string, object> context)
        {
            return _rules.Values
                .Where(r => IsRuleApplicable(r, tokenId, usageType, context))
                .OrderBy(r => r.Priority)
                .ToList();
        }

        public async Task<TokenUsageRecord> GetTokenUsageRecord(string tokenId)
        {
            return _usageRecords.TryGetValue(tokenId, out var record) ? record : null;
        }

        public async Task<List<TokenUsageRecord>> GetAllUsageRecords()
        {
            return _usageRecords.Values.ToList();
        }

        public async Task<bool> IsTokenSuspended(string tokenId)
        {
            // Implementation would check suspended tokens list
            return false;
        }

        public async Task<List<string>> GetTokenPreservationRecommendations()
        {
            var recommendations = new List<string>();

            foreach (var usage in _usageRecords.Values)
            {
                if (usage.UsageCount > 5 && !usage.WasSuccessful)
                {
                    recommendations.Add($"Consider suspending token {usage.TokenId} due to repeated failures");
                }

                if (usage.UsageCount == 0)
                {
                    recommendations.Add($"Token {usage.TokenId} has never been used - consider cleanup");
                }
            }

            return recommendations;
        }

        public void ClearUsageRecords()
        {
            _usageRecords.Clear();
            Console.WriteLine("Token usage records cleared");
        }

        public void Dispose()
        {
            _rules.Clear();
            _usageRecords.Clear();
        }
    }
}
