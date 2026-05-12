#!/usr/bin/env python3
"""
Genesis Puller Environment Setup
Python virtual environment with Dockerized network box for .NET runtime
"""

import os
import sys
import subprocess
import venv
from pathlib import Path

def create_python_venv():
    """Create Python virtual environment"""
    print("🐍 Creating Python virtual environment...")
    
    venv_path = Path("venv")
    if not venv_path.exists():
        venv.create(venv_path, with_pip=True)
        print(f"✅ Virtual environment created at {venv_path}")
    else:
        print(f"✅ Virtual environment already exists at {venv_path}")
    
    return venv_path

def install_python_dependencies(venv_path):
    """Install required Python packages"""
    print("📦 Installing Python dependencies...")
    
    pip_path = venv_path / "Scripts" / "pip.exe" if os.name == "nt" else venv_path / "bin" / "pip"
    
    packages = [
        "requests",
        "cryptography",
        "websockets",
        "aiohttp",
        "docker",
        "python-dotenv",
        "psutil",
        "pywin32" if os.name == "nt" else "python3-xlib"
    ]
    
    for package in packages:
        try:
            subprocess.run([str(pip_path), "install", package], check=True, capture_output=True)
            print(f"✅ Installed {package}")
        except subprocess.CalledProcessError as e:
            print(f"❌ Failed to install {package}: {e}")

def create_docker_network_box():
    """Create Dockerized network box for .NET runtime"""
    print("🐳 Creating Dockerized network box...")
    
    dockerfile_content = """
FROM mcr.microsoft.com/dotnet/runtime:6.0 AS base
WORKDIR /app

# Install system dependencies
RUN apt-get update && apt-get install -y \\
    wget \\
    curl \\
    unzip \\
    git \\
    && rm -rf /var/lib/apt/lists/*

# Install Vulkan and OpenCL support
RUN apt-get update && apt-get install -y \\
    libvulkan1 \\
    vulkan-tools \\
    opencl-headers \\
    ocl-icd-opencl-dev \\
    && rm -rf /var/lib/apt/lists/*

# Set up network environment
ENV NETWORK_MODE=bridge
ENV DNS_SERVERS=8.8.8.8,8.8.4.4

# Expose ports for network communication
EXPOSE 8080
EXPOSE 8443
EXPOSE 3000

# Health check
HEALTHCHECK --interval=30s --timeout=10s --start-period=5s --retries=3 \\
    CMD curl -f http://localhost:8080/health || exit 1

CMD ["dotnet", "GenesisPuller.dll"]
"""

    docker_compose_content = """
version: '3.8'

services:
  genesis-puller:
    build:
      context: .
      dockerfile: Dockerfile
    container_name: genesis-puller-netbox
    hostname: genesis-netbox
    networks:
      - genesis-network
    ports:
      - "8080:8080"
      - "8443:8443"
      - "3000:3000"
    volumes:
      - ./output:/app/output
      - ./data:/app/data
      - ./logs:/app/logs
    environment:
      - DOTNET_ENVIRONMENT=Production
      - NETWORK_MODE=VirtualBox
      - GPU_ACCELERATION=true
      - VULKAN_SUPPORT=true
      - OPENCL_SUPPORT=true
    devices:
      - /dev/dri:/dev/dri
    privileged: true
    restart: unless-stopped

  npm-network:
    image: node:18-alpine
    container_name: npm-network-box
    hostname: npm-netbox
    networks:
      - genesis-network
    ports:
      - "3001:3000"
    volumes:
      - ./npm:/app/npm
    working_dir: /app/npm
    command: sh -c "npm install && npm run dev"
    environment:
      - NODE_ENV=production
      - NETWORK_TARGET=genesis-puller
    depends_on:
      - genesis-puller

networks:
  genesis-network:
    driver: bridge
    ipam:
      config:
        - subnet: 172.20.0.0/16
"""

    # Write Dockerfile
    with open("Dockerfile", "w") as f:
        f.write(dockerfile_content)
    print("✅ Dockerfile created")

    # Write docker-compose.yml
    with open("docker-compose.yml", "w") as f:
        f.write(docker_compose_content)
    print("✅ Docker Compose configuration created")

def setup_npm_network():
    """Setup NPM network for Dockerized box"""
    print("📦 Setting up NPM network...")
    
    package_json_content = """
{
  "name": "genesis-puller-network",
  "version": "1.0.0",
  "description": "Network interface for Genesis Puller",
  "main": "index.js",
  "scripts": {
    "dev": "node index.js",
    "start": "node index.js",
    "build": "webpack --mode production",
    "test": "jest"
  },
  "dependencies": {
    "express": "^4.18.2",
    "ws": "^8.13.0",
    "socket.io": "^4.6.1",
    "axios": "^1.4.0",
    "dockerode": "^3.3.5",
    "crypto-js": "^4.1.1",
    "uuid": "^9.0.0"
  },
  "devDependencies": {
    "webpack": "^5.88.0",
    "webpack-cli": "^5.1.4",
    "jest": "^29.5.0",
    "nodemon": "^2.0.22"
  }
}
"""

    index_js_content = """
const express = require('express');
const WebSocket = require('ws');
const Docker = require('dockerode');
const crypto = require('crypto');
const { v4: uuidv4 } = require('uuid');

const app = express();
const port = 3001;

// Initialize Docker connection
const docker = new Docker();

// Middleware
app.use(express.json());
app.use(express.static('public'));

// WebSocket server for real-time communication
const wss = new WebSocket.Server({ port: 3002 });

console.log('🌐 Genesis Puller Network Interface Started');
console.log(`📡 HTTP Server: http://localhost:${port}`);
console.log('🔌 WebSocket Server: ws://localhost:3002');

// Health check endpoint
app.get('/health', (req, res) => {
    res.json({ 
        status: 'healthy', 
        timestamp: new Date().toISOString(),
        service: 'genesis-puller-network'
    });
});

// Docker container management
app.get('/containers', async (req, res) => {
    try {
        const containers = await docker.listContainers({ all: true });
        const genesisContainers = containers.filter(container => 
            container.Names.some(name => name.includes('genesis-puller'))
        );
        res.json(genesisContainers);
    } catch (error) {
        res.status(500).json({ error: error.message });
    }
});

// Network communication with Genesis Puller
app.post('/communicate', async (req, res) => {
    try {
        const { message, target } = req.body;
        
        // Find Genesis Puller container
        const containers = await docker.listContainers();
        const genesisContainer = containers.find(container => 
            container.Names.some(name => name.includes('genesis-puller'))
        );
        
        if (!genesisContainer) {
            return res.status(404).json({ error: 'Genesis Puller container not found' });
        }
        
        const container = docker.getContainer(genesisContainer.Id);
        
        // Execute command in container
        const exec = await container.exec({
            Cmd: ['dotnet', 'GenesisPuller.dll', '--message', message],
            AttachStdout: true,
            AttachStderr: true
        });
        
        const stream = await exec.start();
        
        res.json({ 
            status: 'message sent',
            container: genesisContainer.Id,
            message: message
        });
        
    } catch (error) {
        res.status(500).json({ error: error.message });
    }
});

// WebSocket connections
wss.on('connection', (ws) => {
    console.log('🔌 New WebSocket connection established');
    
    ws.on('message', async (message) => {
        try {
            const data = JSON.parse(message);
            
            if (data.type === 'hardware_query') {
                // Query hardware information from container
                const response = await queryContainerHardware();
                ws.send(JSON.stringify(response));
            } else if (data.type === 'stake_operation') {
                // Handle stake operations
                const response = await handleStakeOperation(data.payload);
                ws.send(JSON.stringify(response));
            }
            
        } catch (error) {
            ws.send(JSON.stringify({ error: error.message }));
        }
    });
    
    ws.on('close', () => {
        console.log('🔌 WebSocket connection closed');
    });
});

async function queryContainerHardware() {
    try {
        const containers = await docker.listContainers();
        const genesisContainer = containers.find(container => 
            container.Names.some(name => name.includes('genesis-puller'))
        );
        
        if (!genesisContainer) {
            return { error: 'Genesis Puller container not found' };
        }
        
        return {
            type: 'hardware_info',
            container: genesisContainer.Id,
            status: 'running',
            timestamp: new Date().toISOString()
        };
        
    } catch (error) {
        return { error: error.message };
    }
}

async function handleStakeOperation(payload) {
    try {
        const { stackId, stakeKey, operation } = payload;
        
        // Generate unique operation ID
        const operationId = uuidv4();
        
        return {
            type: 'stake_response',
            operationId: operationId,
            stackId: stackId,
            operation: operation,
            status: 'processed',
            timestamp: new Date().toISOString(),
            network: 'Bitcoin_Network_Internal',
            project: 'CI_Pipeline_Object_Token'
        };
        
    } catch (error) {
        return { error: error.message };
    }
}

// Start HTTP server
app.listen(port, () => {
    console.log(`🚀 Network interface ready on port ${port}`);
});
"""

    # Create npm directory
    npm_dir = Path("npm")
    npm_dir.mkdir(exist_ok=True)
    
    # Write package.json
    with open(npm_dir / "package.json", "w") as f:
        f.write(package_json_content)
    
    # Write index.js
    with open(npm_dir / "index.js", "w") as f:
        f.write(index_js_content)
    
    print("✅ NPM network interface created")

def create_virtual_box_runtime():
    """Create VirtualBox runtime configuration"""
    print("📦 Creating VirtualBox runtime configuration...")
    
    vbox_config = """
# VirtualBox Runtime Configuration for Genesis Puller

# Network Settings
VBOX_NET_NAME="genesis-network"
VBOX_NET_TYPE="hostonly"
VBOX_IP="192.168.56.1"
VBOX_NETMASK="255.255.255.0"
VBOX_DHCP_LOWER="192.168.56.100"
VBOX_DHCP_UPPER="192.168.56.254"

# Container Runtime
VBOX_DOCKER_BRIDGE="docker0"
VBOX_DOCKER_IP="192.168.56.10"
VBOX_NPM_IP="192.168.56.11"

# Hardware Passthrough
VBOX_GPU_PASSTHROUGH=true
VBOX_VULKAN_SUPPORT=true
VBOX_OPENCL_SUPPORT=true
VBOX_DRI_DEVICES="/dev/dri:/dev/dri"

# Genesis Puller Configuration
VBOX_GENESIS_PORT=8080
VBOX_GENESIS_SSL_PORT=8443
VBOX_NPM_PORT=3001
VBOX_WS_PORT=3002

# Security
VBOX_FIREWALL_RULES="allow 8080,8443,3001,3002"
VBOX_ENCRYPTION="aes-256-cbc"
VBOX_KEY_ROTATION="weekly"

# Performance
VBOX_CPUS=4
VBOX_MEMORY=8192
VBOX_VRAM=256
VBOX_DISK_SIZE="100GB"
"""

    with open("virtualbox.config", "w") as f:
        f.write(vbox_config)
    
    print("✅ VirtualBox configuration created")

def setup_net_runtime():
    """Setup .NET runtime in virtual environment"""
    print("🔧 Setting up .NET runtime...")
    
    runtime_setup = """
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
"""

    with open("setup_net_runtime.sh", "w") as f:
        f.write(runtime_setup)
    
    os.chmod("setup_net_runtime.sh", 0o755)
    print("✅ .NET runtime setup script created")

def main():
    """Main setup function"""
    print("🚀 Genesis Puller Environment Setup")
    print("=" * 50)
    
    # Create Python virtual environment
    venv_path = create_python_venv()
    
    # Install Python dependencies
    install_python_dependencies(venv_path)
    
    # Create Dockerized network box
    create_docker_network_box()
    
    # Setup NPM network
    setup_npm_network()
    
    # Create VirtualBox runtime
    create_virtual_box_runtime()
    
    # Setup .NET runtime
    setup_net_runtime()
    
    print("\n" + "=" * 50)
    print("✅ Environment setup complete!")
    print("\nNext steps:")
    print("1. Activate Python venv: venv\\Scripts\\activate (Windows) or source venv/bin/activate (Linux/Mac)")
    print("2. Build Docker containers: docker-compose up --build")
    print("3. Install NPM dependencies: cd npm && npm install")
    print("4. Start network interface: npm run dev")
    print("5. Run Genesis Puller: dotnet run")
    print("\n🔗 Network endpoints:")
    print("- HTTP API: http://localhost:3001")
    print("- WebSocket: ws://localhost:3002")
    print("- Genesis Puller: http://localhost:8080")
    print("- Health Check: http://localhost:3001/health")

if __name__ == "__main__":
    main()
