
#!/bin/bash
# .NET Runtime Setup for Genesis Puller

# Download .NET runtime
echo "Downloading .NET 6.0 runtime..."
wget -O dotnet-runtime.tar.gz https://download.microsoft.com/download/dotnet/6.0/dotnet-runtime-6.0.16-linux-x64.tar.gz

# Extract runtime
echo "Extracting .NET runtime..."
mkdir -p /opt/dotnet
tar -xzf dotnet-runtime.tar.gz -C /opt/dotnet

# Set environment variables
export DOTNET_ROOT=/opt/dotnet
export PATH=$PATH:/opt/dotnet

# Create symbolic links
ln -sf /opt/dotnet/dotnet /usr/local/bin/dotnet

# Verify installation
echo "Verifying .NET installation..."
dotnet --version

# Install Vulkan SDK
echo "Installing Vulkan SDK..."
wget -O vulkansdk.tar.gz https://sdk.lunarg.com/sdk/download/latest/linux/vulkan-sdk.tar.gz
tar -xzf vulkansdk.tar.gz -C /opt/
export VULKAN_SDK=/opt/vulkansdk
export PATH=$PATH:$VULKAN_SDK/bin

# Install OpenCL ICD loader
echo "Installing OpenCL ICD loader..."
apt-get update && apt-get install -y opencl-icd-loader opencl-clhpp

echo "✅ .NET runtime setup complete"
