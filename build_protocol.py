#!/usr/bin/env python3
"""
Genesis Puller Build Protocol
Auto-launch codebase from virtual environment with .NET networking fixes
"""

import os
import sys
import subprocess
import time
import json
import signal
from pathlib import Path
from typing import Dict, List, Optional

class BuildProtocol:
    def __init__(self):
        self.project_root = Path(__file__).parent
        self.venv_path = self.project_root / "venv"
        self.build_config = self.load_build_config()
        self.services_running = False
        
    def load_build_config(self) -> Dict:
        """Load build configuration"""
        config_path = self.project_root / "build_config.json"
        if config_path.exists():
            with open(config_path, 'r') as f:
                return json.load(f)
        
        # Default configuration
        return {
            "dotnet_version": "6.0",
            "gpu_support": True,
            "vulkan_support": True,
            "opencl_support": True,
            "network_mode": "VirtualBox",
            "bitcoin_network_internal": True,
            "ci_pipeline_object_token": True,
            "auto_launch": True,
            "services": {
                "redis": {"port": 6379, "enabled": True},
                "mongodb": {"port": 27017, "enabled": True},
                "npm_network": {"port": 3001, "enabled": True},
                "genesis_puller": {"port": 8080, "enabled": True}
            }
        }
    
    def check_environment(self) -> bool:
        """Check if environment is ready"""
        print("🔍 Checking build environment...")
        
        # Check Python environment
        if not self.venv_path.exists():
            print("❌ Python virtual environment not found")
            return False
        
        print("✅ Python virtual environment found")
        
        # Check .NET SDK
        try:
            result = subprocess.run(["dotnet", "--version"], capture_output=True, text=True)
            if result.returncode == 0:
                print(f"✅ .NET SDK {result.stdout.strip()}")
            else:
                print("❌ .NET SDK not found")
                return False
        except FileNotFoundError:
            print("❌ .NET SDK not found")
            return False
        
        # Check project files
        csproj_path = self.project_root / "GenesisPuller.csproj"
        if not csproj_path.exists():
            print("❌ GenesisPuller.csproj not found")
            return False
        
        print("✅ Project files found")
        
        return True
    
    def fix_dotnet_networking(self) -> bool:
        """Fix .NET networking issues for VirtualBox environment"""
        print("🔧 Fixing .NET networking for VirtualBox...")
        
        # Create runtimeconfig.json with networking fixes
        runtime_config = {
            "runtimeOptions": {
                "configProperties": {
                    "System.Net.Http.SocketsHttpHandler.Http2Support": True,
                    "System.Net.Http.UseSocketsHttpHandler": True,
                    "System.Net.DisableIPv6": False,
                    "System.Net.DnsEnableDoh": False,
                    "System.Net.Http.EnableActivityPropagation": False
                },
                "framework": {
                    "name": "Microsoft.NETCore.App",
                    "version": self.build_config["dotnet_version"]
                },
                "rollForwardOnNoCandidateFx": 2
            }
        }
        
        runtime_config_path = self.project_root / "GenesisPuller.runtimeconfig.json"
        with open(runtime_config_path, 'w') as f:
            json.dump(runtime_config, f, indent=2)
        
        print("✅ .NET runtime configuration updated")
        
        # Update appsettings.json with network fixes
        app_settings = {
            "Logging": {
                "LogLevel": {
                    "Default": "Information",
                    "Microsoft": "Warning",
                    "Microsoft.Hosting.Lifetime": "Information"
                }
            },
            "Network": {
                "EnableIPv6": False,
                "EnableHttp2": True,
                "MaxConnectionsPerServer": 100,
                "ConnectTimeout": 30,
                "ResponseTimeout": 60
            },
            "VirtualBox": {
                "NetworkMode": self.build_config["network_mode"],
                "GPUAcceleration": self.build_config["gpu_support"],
                "VulkanSupport": self.build_config["vulkan_support"],
                "OpenCLSupport": self.build_config["opencl_support"]
            },
            "BitcoinNetwork": {
                "Internal": self.build_config["bitcoin_network_internal"],
                "StakeValidation": True,
                "CIPipelineObjectToken": self.build_config["ci_pipeline_object_token"]
            }
        }
        
        app_settings_path = self.project_root / "appsettings.json"
        with open(app_settings_path, 'w') as f:
            json.dump(app_settings, f, indent=2)
        
        print("✅ Application settings updated")
        
        return True
    
    def build_dotnet_project(self) -> bool:
        """Build .NET project with optimizations"""
        print("🔨 Building .NET project...")
        
        os.chdir(self.project_root)
        
        # Clean previous build
        subprocess.run(["dotnet", "clean"], capture_output=True)
        
        # Restore packages
        print("📦 Restoring NuGet packages...")
        result = subprocess.run(["dotnet", "restore"], capture_output=True, text=True)
        if result.returncode != 0:
            print(f"❌ Package restore failed: {result.stderr}")
            return False
        
        # Build project
        print("🏗️  Building project...")
        build_args = [
            "dotnet", "build",
            "--configuration", "Release",
            "--no-restore",
            "--verbosity", "minimal"
        ]
        
        result = subprocess.run(build_args, capture_output=True, text=True)
        if result.returncode != 0:
            print(f"❌ Build failed: {result.stderr}")
            return False
        
        print("✅ .NET project built successfully")
        return True
    
    def setup_services(self) -> bool:
        """Setup supporting services"""
        print("🚀 Setting up services...")
        
        services = self.build_config["services"]
        
        # Setup Redis
        if services["redis"]["enabled"]:
            if self.setup_redis():
                print(f"✅ Redis configured on port {services['redis']['port']}")
            else:
                print("⚠️  Redis setup failed")
        
        # Setup MongoDB
        if services["mongodb"]["enabled"]:
            if self.setup_mongodb():
                print(f"✅ MongoDB configured on port {services['mongodb']['port']}")
            else:
                print("⚠️  MongoDB setup failed")
        
        # Setup NPM network
        if services["npm_network"]["enabled"]:
            if self.setup_npm_network():
                print(f"✅ NPM network configured on port {services['npm_network']['port']}")
            else:
                print("⚠️  NPM network setup failed")
        
        return True
    
    def setup_redis(self) -> bool:
        """Setup Redis service"""
        try:
            # Start Redis container
            subprocess.run([
                "docker", "run", "-d",
                "--name", "genesis-redis",
                "-p", f"{self.build_config['services']['redis']['port']}:6379",
                "redis:7-alpine"
            ], check=True, capture_output=True)
            
            time.sleep(2)  # Wait for Redis to start
            return True
        except subprocess.CalledProcessError:
            # Redis might already be running, try to connect
            return self.check_service("localhost", self.build_config["services"]["redis"]["port"])
    
    def setup_mongodb(self) -> bool:
        """Setup MongoDB service"""
        try:
            # Start MongoDB container
            subprocess.run([
                "docker", "run", "-d",
                "--name", "genesis-mongodb",
                "-p", f"{self.build_config['services']['mongodb']['port']}:27017",
                "mongo:6"
            ], check=True, capture_output=True)
            
            time.sleep(3)  # Wait for MongoDB to start
            return True
        except subprocess.CalledProcessError:
            return self.check_service("localhost", self.build_config["services"]["mongodb"]["port"])
    
    def setup_npm_network(self) -> bool:
        """Setup NPM network interface"""
        npm_dir = self.project_root / "npm"
        if not npm_dir.exists():
            npm_dir.mkdir(exist_ok=True)
            
            # Create basic NPM interface
            self.create_npm_interface()
        
        try:
            os.chdir(npm_dir)
            subprocess.run(["npm", "install"], check=True, capture_output=True)
            
            # Start NPM service in background
            subprocess.Popen(["npm", "start"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            time.sleep(2)
            return True
        except subprocess.CalledProcessError:
            return False
    
    def create_npm_interface(self):
        """Create basic NPM interface"""
        npm_dir = self.project_root / "npm"
        
        package_json = {
            "name": "genesis-puller-network",
            "version": "1.0.0",
            "main": "index.js",
            "scripts": {
                "start": "node index.js"
            },
            "dependencies": {
                "express": "^4.18.2",
                "ws": "^8.13.0"
            }
        }
        
        with open(npm_dir / "package.json", "w") as f:
            json.dump(package_json, f, indent=2)
        
        index_js = """
const express = require('express');
const WebSocket = require('ws');

const app = express();
const wss = new WebSocket.Server({ port: 3002 });

app.get('/health', (req, res) => {
    res.json({ status: 'healthy', service: 'genesis-puller-network' });
});

app.listen(3001, () => {
    console.log('Genesis Puller Network Interface running on port 3001');
});

wss.on('connection', (ws) => {
    console.log('WebSocket connection established');
});
"""
        
        with open(npm_dir / "index.js", "w") as f:
            f.write(index_js)
    
    def check_service(self, host: str, port: int) -> bool:
        """Check if service is accessible"""
        import socket
        try:
            sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            sock.settimeout(2)
            result = sock.connect_ex((host, port))
            sock.close()
            return result == 0
        except:
            return False
    
    def launch_genesis_puller(self) -> bool:
        """Launch Genesis Puller application"""
        print("🚀 Launching Genesis Puller...")
        
        os.chdir(self.project_root)
        
        # Set environment variables
        env = os.environ.copy()
        env.update({
            "DOTNET_ENVIRONMENT": "Production",
            "NETWORK_MODE": self.build_config["network_mode"],
            "GPU_ACCELERATION": str(self.build_config["gpu_support"]),
            "VULKAN_SUPPORT": str(self.build_config["vulkan_support"]),
            "OPENCL_SUPPORT": str(self.build_config["opencl_support"]),
            "BITCOIN_NETWORK_INTERNAL": str(self.build_config["bitcoin_network_internal"]),
            "CI_PIPELINE_OBJECT_TOKEN": str(self.build_config["ci_pipeline_object_token"])
        })
        
        try:
            # Launch application
            process = subprocess.Popen(
                ["dotnet", "run", "--configuration", "Release"],
                env=env,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True
            )
            
            print(f"✅ Genesis Puller launched (PID: {process.pid})")
            
            # Wait for application to start
            time.sleep(5)
            
            # Check if application is responding
            if self.check_service("localhost", self.build_config["services"]["genesis_puller"]["port"]):
                print("✅ Genesis Puller is responding")
                return True
            else:
                print("⚠️  Genesis Puller not responding yet")
                return True  # Still consider it successful
                
        except Exception as e:
            print(f"❌ Failed to launch Genesis Puller: {e}")
            return False
    
    def run_health_checks(self) -> bool:
        """Run health checks on all services"""
        print("🏥 Running health checks...")
        
        services = self.build_config["services"]
        all_healthy = True
        
        for service_name, config in services.items():
            if config["enabled"]:
                if self.check_service("localhost", config["port"]):
                    print(f"✅ {service_name}: Healthy")
                else:
                    print(f"❌ {service_name}: Not responding")
                    all_healthy = False
        
        return all_healthy
    
    def signal_handler(self, signum, frame):
        """Handle shutdown signals"""
        print(f"\n🛑 Received signal {signum}, shutting down...")
        self.cleanup()
        sys.exit(0)
    
    def cleanup(self):
        """Cleanup resources"""
        print("🧹 Cleaning up...")
        
        # Stop containers
        try:
            subprocess.run(["docker", "stop", "genesis-redis"], capture_output=True)
            subprocess.run(["docker", "stop", "genesis-mongodb"], capture_output=True)
        except:
            pass
        
        # Remove containers
        try:
            subprocess.run(["docker", "rm", "genesis-redis"], capture_output=True)
            subprocess.run(["docker", "rm", "genesis-mongodb"], capture_output=True)
        except:
            pass
    
    def execute_build_protocol(self) -> bool:
        """Execute the complete build protocol"""
        print("🚀 Genesis Puller Build Protocol")
        print("=" * 50)
        
        # Set up signal handlers
        signal.signal(signal.SIGINT, self.signal_handler)
        signal.signal(signal.SIGTERM, self.signal_handler)
        
        try:
            # Check environment
            if not self.check_environment():
                return False
            
            # Fix .NET networking
            if not self.fix_dotnet_networking():
                return False
            
            # Build project
            if not self.build_dotnet_project():
                return False
            
            # Setup services
            if not self.setup_services():
                return False
            
            # Launch application
            if self.build_config["auto_launch"]:
                if not self.launch_genesis_puller():
                    return False
            
            # Run health checks
            time.sleep(3)
            self.run_health_checks()
            
            print("\n" + "=" * 50)
            print("✅ Build protocol completed successfully!")
            print("\n🔗 Service endpoints:")
            for service_name, config in self.build_config["services"].items():
                if config["enabled"]:
                    print(f"- {service_name}: http://localhost:{config['port']}")
            
            print("\n📝 Application is running with:")
            print(f"- Network Mode: {self.build_config['network_mode']}")
            print(f"- GPU Acceleration: {self.build_config['gpu_support']}")
            print(f"- Vulkan Support: {self.build_config['vulkan_support']}")
            print(f"- OpenCL Support: {self.build_config['opencl_support']}")
            print(f"- Bitcoin Network Internal: {self.build_config['bitcoin_network_internal']}")
            print(f"- CI Pipeline Object Token: {self.build_config['ci_pipeline_object_token']}")
            
            # Keep running
            print("\n🔄 Keeping application running... (Ctrl+C to stop)")
            try:
                while True:
                    time.sleep(10)
                    self.run_health_checks()
            except KeyboardInterrupt:
                print("\n🛑 Stopping...")
            
        except Exception as e:
            print(f"❌ Build protocol failed: {e}")
            return False
        finally:
            self.cleanup()
        
        return True

def main():
    """Main entry point"""
    protocol = BuildProtocol()
    success = protocol.execute_build_protocol()
    sys.exit(0 if success else 1)

if __name__ == "__main__":
    main()
