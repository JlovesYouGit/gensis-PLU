
FROM mcr.microsoft.com/dotnet/runtime:6.0 AS base
WORKDIR /app

# Install system dependencies
RUN apt-get update && apt-get install -y \
    wget \
    curl \
    unzip \
    git \
    && rm -rf /var/lib/apt/lists/*

# Install Vulkan and OpenCL support
RUN apt-get update && apt-get install -y \
    libvulkan1 \
    vulkan-tools \
    opencl-headers \
    ocl-icd-opencl-dev \
    && rm -rf /var/lib/apt/lists/*

# Set up network environment
ENV NETWORK_MODE=bridge
ENV DNS_SERVERS=8.8.8.8,8.8.4.4

# Expose ports for network communication
EXPOSE 8080
EXPOSE 8443
EXPOSE 3000

# Health check
HEALTHCHECK --interval=30s --timeout=10s --start-period=5s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

CMD ["dotnet", "GenesisPuller.dll"]
