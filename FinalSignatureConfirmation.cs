using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class FinalSignatureParameters
    {
        public string ParameterId { get; set; }
        public string CreatorSignature { get; set; }
        public string GPUSignature { get; set; }
        public string CoinTokenId { get; set; }
        public string FlagId { get; set; }
        public DateTime ParameterTimestamp { get; set; }
        public BigInteger ParameterWeight { get; set; }
        public string ValidationHash { get; set; }
        public bool IsGPUAccepted { get; set; }
        public bool IsCreatorSigned { get; set; }
        public Dictionary<string, object> ParameterMetadata { get; set; }
    }

    public class CompletedCoinTokenFlag
    {
        public string FlagId { get; set; }
        public string CoinTokenId { get; set; }
        public string FlagType { get; set; }
        public string FlagStatus { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime CompletedAt { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsGPUAccepted { get; set; }
        public bool IsCreatorConfirmed { get; set; }
        public string FinalSignature { get; set; }
        public BigInteger TokenValue { get; set; }
        public string GPUAcceptanceProof { get; set; }
        public string CreatorConfirmationProof { get; set; }
        public List<string> SignatureParameters { get; set; }
    }

    public class GPUAcceptance
    {
        public string AcceptanceId { get; set; }
        public string GPUId { get; set; }
        public string CoinTokenId { get; set; }
        public string FlagId { get; set; }
        public DateTime AcceptedAt { get; set; }
        public string GPUSignature { get; set; }
        public bool IsValid { get; set; }
        public string AcceptanceProof { get; set; }
        public BigInteger AcceptanceWeight { get; set; }
        public int ConfidenceLevel { get; set; }
    }

    public class CreatorFinalSignature
    {
        public string SignatureId { get; set; }
        public string CreatorIdentity { get; set; }
        public string CoinTokenId { get; set; }
        public string FlagId { get; set; }
        public string FinalSignatureHash { get; set; }
        public DateTime SignedAt { get; set; }
        public bool IsConfirmed { get; set; }
        public string SignatureProof { get; set; }
        public BigInteger SignatureValue { get; set; }
        public string SignatureMetadata { get; set; }
        public List<string> ParameterIds { get; set; }
    }

    public class FinalSignatureConfirmation
    {
        private readonly ConcurrentDictionary<string, FinalSignatureParameters> _signatureParameters;
        private readonly ConcurrentDictionary<string, CompletedCoinTokenFlag> _completedFlags;
        private readonly ConcurrentDictionary<string, GPUAcceptance> _gpuAcceptances;
        private readonly ConcurrentDictionary<string, CreatorFinalSignature> _creatorSignatures;
        private readonly GPUResourceManager _gpuManager;
        private readonly GenesisValidator _genesisValidator;
        private readonly BitcoinSignatureProcessor _bitcoinProcessor;

        // Final confirmation constants
        private const string FINAL_SIGNATURE_PREFIX = "FINAL_SIG_";
        private const string GPU_ACCEPTANCE_PREFIX = "GPU_ACC_";
        private const string CREATOR_CONFIRMATION_PREFIX = "CREATOR_CONF_";
        private const int MAX_CONFIDENCE_LEVEL = 100;

        public FinalSignatureConfirmation(GPUResourceManager gpuManager, GenesisValidator genesisValidator, BitcoinSignatureProcessor bitcoinProcessor)
        {
            _signatureParameters = new ConcurrentDictionary<string, FinalSignatureParameters>();
            _completedFlags = new ConcurrentDictionary<string, CompletedCoinTokenFlag>();
            _gpuAcceptances = new ConcurrentDictionary<string, GPUAcceptance>();
            _creatorSignatures = new ConcurrentDictionary<string, CreatorFinalSignature>();
            _gpuManager = gpuManager;
            _genesisValidator = genesisValidator;
            _bitcoinProcessor = bitcoinProcessor;
        }

        public async Task<string> PassSignatureParameters(string coinTokenId, string flagId, BigInteger parameterWeight)
        {
            var parameterId = Guid.NewGuid().ToString("N")[..16];
            
            // Get creator signature
            var creatorValidation = await _genesisValidator.ValidateGenesisAsCreator();
            var creatorSignature = creatorValidation.GenesisSignature;
            
            // Get GPU signature
            var gpuStatus = _gpuManager.GetGPUStatus();
            var gpuId = gpuStatus.Count > 0 ? gpuStatus[0].GPUId : "simulated_0";
            var gpuSignature = GenerateGPUSignature(gpuId, coinTokenId, flagId);
            
            var parameters = new FinalSignatureParameters
            {
                ParameterId = parameterId,
                CreatorSignature = creatorSignature,
                GPUSignature = gpuSignature,
                CoinTokenId = coinTokenId,
                FlagId = flagId,
                ParameterTimestamp = DateTime.UtcNow,
                ParameterWeight = parameterWeight,
                ValidationHash = GenerateValidationHash(parameterId, creatorSignature, gpuSignature),
                IsGPUAccepted = false,
                IsCreatorSigned = true,
                ParameterMetadata = new Dictionary<string, object>
                {
                    ["gpu_id"] = gpuId,
                    ["creator_confirmed"] = true,
                    ["parameter_source"] = "FINAL_CONFIRMATION",
                    ["weight_multiplier"] = 2.0
                }
            };

            _signatureParameters[parameterId] = parameters;
            
            Console.WriteLine($"Signature parameters passed: {parameterId}");
            Console.WriteLine($"Creator Signature: {creatorSignature}");
            Console.WriteLine($"GPU Signature: {gpuSignature}");
            Console.WriteLine($"Coin Token: {coinTokenId}, Flag: {flagId}");
            
            return parameterId;
        }

        private string GenerateGPUSignature(string gpuId, string coinTokenId, string flagId)
        {
            using (var sha256 = SHA256.Create())
            {
                var signatureData = Encoding.UTF8.GetBytes($"{gpuId}_{coinTokenId}_{flagId}_{DateTime.UtcNow.Ticks}");
                var hash = sha256.ComputeHash(signatureData);
                return $"{GPU_ACCEPTANCE_PREFIX}{Convert.ToBase64String(hash)}";
            }
        }

        private string GenerateValidationHash(string parameterId, string creatorSignature, string gpuSignature)
        {
            using (var sha256 = SHA256.Create())
            {
                var validationData = Encoding.UTF8.GetBytes($"{parameterId}_{creatorSignature}_{gpuSignature}");
                var hash = sha256.ComputeHash(validationData);
                return Convert.ToBase64String(hash);
            }
        }

        public async Task<bool> MarkCompletedCoinTokenFlag(string coinTokenId, string flagId, List<string> parameterIds)
        {
            var flagIdFull = $"{coinTokenId}_{flagId}";
            
            // Check if all parameters exist and are valid
            var validParameters = new List<string>();
            foreach (var paramId in parameterIds)
            {
                if (_signatureParameters.TryGetValue(paramId, out var param) && 
                    param.IsCreatorSigned && 
                    param.CoinTokenId == coinTokenId && 
                    param.FlagId == flagId)
                {
                    validParameters.Add(paramId);
                }
            }

            if (validParameters.Count == 0)
            {
                Console.WriteLine($"No valid parameters for coin token {coinTokenId}, flag {flagId}");
                return false;
            }

            var completedFlag = new CompletedCoinTokenFlag
            {
                FlagId = flagIdFull,
                CoinTokenId = coinTokenId,
                FlagType = "COMPLETED_COIN_TOKEN",
                FlagStatus = "PENDING_GPU_ACCEPTANCE",
                CreatedAt = DateTime.UtcNow,
                CompletedAt = DateTime.UtcNow,
                IsCompleted = true,
                IsGPUAccepted = false,
                IsCreatorConfirmed = true,
                FinalSignature = null,
                TokenValue = validParameters.Select(p => _signatureParameters[p].ParameterWeight).Aggregate(BigInteger.Zero, (sum, w) => sum + w),
                GPUAcceptanceProof = null,
                CreatorConfirmationProof = GenerateCreatorConfirmationProof(validParameters),
                SignatureParameters = validParameters
            };

            _completedFlags[flagIdFull] = completedFlag;
            
            Console.WriteLine($"Completed coin token flag: {flagIdFull} with {validParameters.Count} parameters");
            
            // Request GPU acceptance
            await RequestGPUAcceptance(flagIdFull);
            
            return true;
        }

        private string GenerateCreatorConfirmationProof(List<string> parameterIds)
        {
            using (var sha256 = SHA256.Create())
            {
                var proofData = Encoding.UTF8.GetBytes($"CREATOR_PROOF_{string.Join(",", parameterIds)}_{DateTime.UtcNow.Ticks}");
                var hash = sha256.ComputeHash(proofData);
                return $"{CREATOR_CONFIRMATION_PREFIX}{Convert.ToBase64String(hash)}";
            }
        }

        private async Task RequestGPUAcceptance(string flagId)
        {
            if (!_completedFlags.TryGetValue(flagId, out var flag))
            {
                return;
            }

            // Get GPU status
            var gpuStatus = _gpuManager.GetGPUStatus();
            var gpuId = gpuStatus.Count > 0 ? gpuStatus[0].GPUId : "simulated_0";
            
            var acceptance = new GPUAcceptance
            {
                AcceptanceId = Guid.NewGuid().ToString("N")[..12],
                GPUId = gpuId,
                CoinTokenId = flag.CoinTokenId,
                FlagId = flag.FlagId,
                AcceptedAt = DateTime.UtcNow,
                GPUSignature = GenerateGPUSignature(gpuId, flag.CoinTokenId, flag.FlagId),
                IsValid = true,
                AcceptanceProof = GenerateAcceptanceProof(flag.FlagId, gpuId),
                AcceptanceWeight = flag.TokenValue,
                ConfidenceLevel = MAX_CONFIDENCE_LEVEL
            };

            _gpuAcceptances[acceptance.AcceptanceId] = acceptance;
            
            // Mark flag as GPU accepted
            flag.IsGPUAccepted = true;
            flag.FlagStatus = "GPU_ACCEPTED";
            flag.GPUAcceptanceProof = acceptance.AcceptanceProof;
            
            Console.WriteLine($"GPU acceptance completed: {acceptance.AcceptanceId}");
            Console.WriteLine($"GPU: {gpuId}, Flag: {flag.FlagId}");
            Console.WriteLine($"Confidence Level: {MAX_CONFIDENCE_LEVEL}%");
            
            // Request final creator signature
            await RequestFinalCreatorSignature(flagId);
        }

        private string GenerateAcceptanceProof(string flagId, string gpuId)
        {
            using (var sha256 = SHA256.Create())
            {
                var proofData = Encoding.UTF8.GetBytes($"GPU_PROOF_{flagId}_{gpuId}_{DateTime.UtcNow.Ticks}");
                var hash = sha256.ComputeHash(proofData);
                return Convert.ToBase64String(hash);
            }
        }

        private async Task RequestFinalCreatorSignature(string flagId)
        {
            if (!_completedFlags.TryGetValue(flagId, out var flag))
            {
                return;
            }

            // Get creator validation
            var creatorValidation = await _genesisValidator.ValidateGenesisAsCreator();
            
            var finalSignature = new CreatorFinalSignature
            {
                SignatureId = Guid.NewGuid().ToString("N")[..16],
                CreatorIdentity = creatorValidation.CreatorIdentity,
                CoinTokenId = flag.CoinTokenId,
                FlagId = flag.FlagId,
                FinalSignatureHash = GenerateFinalSignatureHash(flag, creatorValidation),
                SignedAt = DateTime.UtcNow,
                IsConfirmed = true,
                SignatureProof = GenerateSignatureProof(flag.FlagId, creatorValidation.CreatorIdentity),
                SignatureValue = flag.TokenValue * 2, // Double value for final signature
                SignatureMetadata = JsonSerializer.Serialize(new
                {
                    creator_confirmed = true,
                    gpu_accepted = flag.IsGPUAccepted,
                    final_confirmation = true,
                    signature_level = "MAXIMUM",
                    creator_address = await GetCreatorAddress()
                }),
                ParameterIds = flag.SignatureParameters
            };

            _creatorSignatures[finalSignature.SignatureId] = finalSignature;
            
            // Mark flag as finally confirmed
            flag.IsCreatorConfirmed = true;
            flag.FlagStatus = "FINAL_CONFIRMATION";
            flag.FinalSignature = finalSignature.FinalSignatureHash;
            
            Console.WriteLine($"Final creator signature completed: {finalSignature.SignatureId}");
            Console.WriteLine($"Creator: {finalSignature.CreatorIdentity}");
            Console.WriteLine($"Final Signature: {finalSignature.FinalSignatureHash}");
            Console.WriteLine($"Signature Value: {finalSignature.SignatureValue}");
            Console.WriteLine($"Status: FINAL_CONFIRMATION - SIGNED BY CREATOR");
        }

        private string GenerateFinalSignatureHash(CompletedCoinTokenFlag flag, GenesisValidation creatorValidation)
        {
            using (var sha256 = SHA256.Create())
            {
                var signatureData = Encoding.UTF8.GetBytes(
                    $"FINAL_{flag.FlagId}_{flag.CoinTokenId}_{creatorValidation.GenesisSignature}_{flag.TokenValue}_{DateTime.UtcNow.Ticks}"
                );
                var hash = sha256.ComputeHash(signatureData);
                return $"{FINAL_SIGNATURE_PREFIX}{Convert.ToBase64String(hash)}";
            }
        }

        private string GenerateSignatureProof(string flagId, string creatorIdentity)
        {
            using (var sha256 = SHA256.Create())
            {
                var proofData = Encoding.UTF8.GetBytes($"SIGNATURE_PROOF_{flagId}_{creatorIdentity}_{DateTime.UtcNow.Ticks}");
                var hash = sha256.ComputeHash(proofData);
                return Convert.ToBase64String(hash);
            }
        }

        private async Task<string> GetCreatorAddress()
        {
            var creator = await _genesisValidator.GetCreatorIdentity();
            return creator?.GenesisAddress ?? "UNKNOWN";
        }

        public async Task<CompletedCoinTokenFlag> GetCompletedFlag(string flagId)
        {
            return _completedFlags.TryGetValue(flagId, out var flag) ? flag : null;
        }

        public async Task<List<CompletedCoinTokenFlag>> GetFinalConfirmedFlags()
        {
            return _completedFlags.Values
                .Where(f => f.IsGPUAccepted && f.IsCreatorConfirmed && f.FlagStatus == "FINAL_CONFIRMATION")
                .ToList();
        }

        public async Task<Dictionary<string, object>> GetFinalConfirmationStatistics()
        {
            var totalFlags = _completedFlags.Count;
            var gpuAcceptedFlags = _completedFlags.Values.Count(f => f.IsGPUAccepted);
            var creatorConfirmedFlags = _completedFlags.Values.Count(f => f.IsCreatorConfirmed);
            var finalConfirmedFlags = _completedFlags.Values.Count(f => f.FlagStatus == "FINAL_CONFIRMATION");
            var totalParameters = _signatureParameters.Count;
            var totalGPUAcceptances = _gpuAcceptances.Count;
            var totalCreatorSignatures = _creatorSignatures.Count;

            return new Dictionary<string, object>
            {
                ["total_flags"] = totalFlags,
                ["gpu_accepted_flags"] = gpuAcceptedFlags,
                ["creator_confirmed_flags"] = creatorConfirmedFlags,
                ["final_confirmed_flags"] = finalConfirmedFlags,
                ["total_parameters"] = totalParameters,
                ["total_gpu_acceptances"] = totalGPUAcceptances,
                ["total_creator_signatures"] = totalCreatorSignatures,
                ["gpu_acceptance_rate"] = totalFlags > 0 ? ((double)gpuAcceptedFlags / totalFlags * 100).ToString("F2") + "%" : "0%",
                ["creator_confirmation_rate"] = totalFlags > 0 ? ((double)creatorConfirmedFlags / totalFlags * 100).ToString("F2") + "%" : "0%",
                ["final_confirmation_rate"] = totalFlags > 0 ? ((double)finalConfirmedFlags / totalFlags * 100).ToString("F2") + "%" : "0%",
                ["max_confidence_level"] = MAX_CONFIDENCE_LEVEL,
                ["creator_signature_status"] = "SIGNED_BY_CREATOR"
            };
        }

        public void Dispose()
        {
            _signatureParameters.Clear();
            _completedFlags.Clear();
            _gpuAcceptances.Clear();
            _creatorSignatures.Clear();
        }
    }
}
