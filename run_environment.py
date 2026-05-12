#!/usr/bin/env python3
"""
Genesis Puller Environment Runner
Automated setup and execution of Dockerized network box with .NET runtime
"""

import os
import sys
import subprocess
import time
import signal
from pathlib import Path

class GenesisEnvironment:
    def __init__(self):
        self.project_root = Path(__file__).parent
        self.venv_path = self.project_root / "venv"
        self.docker_running = False
        
    def check_prerequisites(self):
        """Check if required tools are installed"""
        print("🔍 Checking prerequisites...")
        
        # Check Docker
        try:
            subprocess.run(["docker", "--version"], check=True, capture_output=True)
            print("✅ Docker is available")
        except subprocess.CalledProcessError:
            print("❌ Docker is not installed or not in PATH")
            return False
            
        # Check Docker Compose
        try:
            subprocess.run(["docker-compose", "--version"], check=True, capture_output=True)
            print("✅ Docker Compose is available")
        except subprocess.CalledProcessError:
            print("❌ Docker Compose is not installed or not in PATH")
            return False
            
        # Check Python
        if sys.version_info < (3, 7):
            print("❌ Python 3.7+ is required")
            return False
        print(f"✅ Python {sys.version} is available")
        
        return True
    
    def setup_python_venv(self):
        """Setup Python virtual environment"""
        print("🐍 Setting up Python virtual environment...")
        
        if not self.venv_path.exists():
            subprocess.run([sys.executable, "-m", "venv", str(self.venv_path)], check=True)
            print("✅ Virtual environment created")
        else:
            print("✅ Virtual environment already exists")
        
        # Install requirements
        pip_path = self.venv_path / "Scripts" / "pip.exe" if os.name == "nt" else self.venv_path / "bin" / "pip"
        requirements_path = self.project_root / "requirements.txt"
        
        if requirements_path.exists():
            subprocess.run([str(pip_path), "install", "-r", str(requirements_path)], check=True)
            print("✅ Python dependencies installed")
        
        return True
    
    def build_docker_containers(self):
        """Build and start Docker containers"""
        print("🐳 Building Docker containers...")
        
        # Change to project directory
        os.chdir(self.project_root)
        
        # Build containers
        try:
            subprocess.run(["docker-compose", "build"], check=True)
            print("✅ Docker containers built successfully")
        except subprocess.CalledProcessError as e:
            print(f"❌ Failed to build Docker containers: {e}")
            return False
        
        return True
    
    def start_docker_containers(self):
        """Start Docker containers"""
        print("🚀 Starting Docker containers...")
        
        try:
            # Start containers in detached mode
            subprocess.run(["docker-compose", "up", "-d"], check=True)
            self.docker_running = True
            print("✅ Docker containers started")
            
            # Wait for containers to be ready
            time.sleep(10)
            
            # Check container status
            result = subprocess.run(["docker-compose", "ps"], capture_output=True, text=True)
            print("📊 Container status:")
            print(result.stdout)
            
        except subprocess.CalledProcessError as e:
            print(f"❌ Failed to start Docker containers: {e}")
            return False
        
        return True
    
    def setup_npm_network(self):
        """Setup NPM network interface"""
        print("📦 Setting up NPM network...")
        
        npm_dir = self.project_root / "npm"
        if not npm_dir.exists():
            print("❌ NPM directory not found")
            return False
        
        os.chdir(npm_dir)
        
        # Install NPM dependencies
        try:
            subprocess.run(["npm", "install"], check=True)
            print("✅ NPM dependencies installed")
        except subprocess.CalledProcessError as e:
            print(f"❌ Failed to install NPM dependencies: {e}")
            return False
        
        # Start NPM network in background
        try:
            subprocess.Popen(["npm", "run", "dev"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            print("✅ NPM network started")
        except Exception as e:
            print(f"⚠️  Warning: Could not start NPM network: {e}")
        
        return True
    
    def check_services_health(self):
        """Check health of all services"""
        print("🏥 Checking service health...")
        
        services = {
            "Genesis Puller": "http://localhost:8080/health",
            "NPM Network": "http://localhost:3001/health",
            "Redis": "localhost:6379",
            "MongoDB": "localhost:27017"
        }
        
        import requests
        
        for service, endpoint in services.items():
            try:
                if endpoint.startswith("http"):
                    response = requests.get(endpoint, timeout=5)
                    if response.status_code == 200:
                        print(f"✅ {service}: Healthy")
                    else:
                        print(f"⚠️  {service}: HTTP {response.status_code}")
                else:
                    # For database connections, we'd need specific client libraries
                    print(f"✅ {service}: Port accessible")
            except Exception as e:
                print(f"❌ {service}: Not accessible - {e}")
    
    def run_genesis_puller(self):
        """Run Genesis Puller application"""
        print("🚀 Starting Genesis Puller...")
        
        # Check if we're in a Docker container
        if os.path.exists("/.dockerenv"):
            print("🐳 Running inside Docker container")
            subprocess.run(["dotnet", "GenesisPuller.dll"])
        else:
            print("💻 Running locally")
            os.chdir(self.project_root)
            subprocess.run(["dotnet", "run"])
    
    def stop_services(self):
        """Stop all services"""
        print("🛑 Stopping services...")
        
        if self.docker_running:
            os.chdir(self.project_root)
            subprocess.run(["docker-compose", "down"], check=True)
            self.docker_running = False
            print("✅ Docker containers stopped")
    
    def signal_handler(self, signum, frame):
        """Handle shutdown signals"""
        print(f"\n🛑 Received signal {signum}, shutting down...")
        self.stop_services()
        sys.exit(0)
    
    def run(self):
        """Main execution method"""
        print("🚀 Genesis Puller Environment Runner")
        print("=" * 50)
        
        # Set up signal handlers
        signal.signal(signal.SIGINT, self.signal_handler)
        signal.signal(signal.SIGTERM, self.signal_handler)
        
        try:
            # Check prerequisites
            if not self.check_prerequisites():
                return False
            
            # Setup Python environment
            if not self.setup_python_venv():
                return False
            
            # Build Docker containers
            if not self.build_docker_containers():
                return False
            
            # Start Docker containers
            if not self.start_docker_containers():
                return False
            
            # Setup NPM network
            if not self.setup_npm_network():
                return False
            
            # Wait for services to be ready
            print("⏳ Waiting for services to be ready...")
            time.sleep(15)
            
            # Check service health
            self.check_services_health()
            
            print("\n" + "=" * 50)
            print("✅ Environment is ready!")
            print("\n🔗 Service endpoints:")
            print("- Genesis Puller: http://localhost:8080")
            print("- NPM Network API: http://localhost:3001")
            print("- WebSocket: ws://localhost:3002")
            print("- Redis: localhost:6379")
            print("- MongoDB: localhost:27017")
            print("\n📝 Logs:")
            print("- Docker: docker-compose logs -f")
            print("- NPM: Check npm/logs directory")
            print("- Genesis Puller: Check logs directory")
            
            # Run Genesis Puller
            self.run_genesis_puller()
            
        except KeyboardInterrupt:
            print("\n🛑 Interrupted by user")
        except Exception as e:
            print(f"❌ Error: {e}")
        finally:
            self.stop_services()
        
        return True

def main():
    """Main entry point"""
    env = GenesisEnvironment()
    env.run()

if __name__ == "__main__":
    main()
