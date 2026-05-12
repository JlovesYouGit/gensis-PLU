# Genesis Puller Environment Setup

This document describes how to set up the Genesis Puller environment with Python virtual environment, Dockerized network box, and .NET runtime.

## Prerequisites

- Docker and Docker Compose
- Python 3.7+
- .NET 6.0 SDK (for local development)
- Vulkan and OpenCL support (for GPU acceleration)

## Quick Start

### 1. Automated Setup

```bash
# Run the automated setup script
python setup_environment.py

# Or run the environment directly
python run_environment.py
```

### 2. Manual Setup

#### Python Virtual Environment

```bash
# Create virtual environment
python -m venv venv

# Activate (Windows)
venv\Scripts\activate

# Activate (Linux/Mac)
source venv/bin/activate

# Install dependencies
pip install -r requirements.txt
```

#### Docker Network Box

```bash
# Build and start containers
docker-compose up --build -d

# Check container status
docker-compose ps

# View logs
docker-compose logs -f
```

#### NPM Network Interface

```bash
cd npm

# Install dependencies
npm install

# Start network interface
npm run dev
```

## Architecture

### Components

1. **Python Virtual Environment** (`venv/`)
   - Python dependencies for system interaction
   - Hardware communication libraries
   - Docker management tools

2. **Docker Network Box** (`docker-compose.yml`)
   - Genesis Puller container with GPU support
   - NPM network interface container
   - Redis cache container
   - MongoDB storage container

3. **VirtualBox Runtime** (`virtualbox.config`)
   - Network configuration
   - Hardware passthrough settings
   - Security parameters

4. **NPM Network Interface** (`npm/`)
   - HTTP API for container communication
   - WebSocket for real-time updates
   - Docker container management

### Network Topology

```
┌─────────────────┐    ┌─────────────────┐
│   Host System    │    │  VirtualBox VM   │
└─────────┬───────┘    └─────────┬───────┘
          │                      │
          │ Docker Network        │
          │ (172.20.0.0/16)       │
          │                      │
┌─────────▼───────┐    ┌─────────▼───────┐
│ Genesis Puller  │    │  NPM Network    │
│   Container     │    │   Container     │
│ 172.20.0.10     │    │ 172.20.0.11     │
└─────────────────┘    └─────────────────┘
```

## Service Endpoints

### Genesis Puller
- **HTTP API**: `http://localhost:8080`
- **HTTPS API**: `https://localhost:8443`
- **Health Check**: `http://localhost:8080/health`

### NPM Network Interface
- **HTTP API**: `http://localhost:3001`
- **WebSocket**: `ws://localhost:3002`
- **Health Check**: `http://localhost:3001/health`

### Database Services
- **Redis**: `localhost:6379`
- **MongoDB**: `localhost:27017`

## GPU Support

### Vulkan Support
- Automatically detects Vulkan runtime
- Zero resource usage detection
- Hardware acceleration enabled

### OpenCL Support
- Multiple vendor support (NVIDIA, AMD, Intel)
- Device enumeration
- Benchmark-style usage

### GPU Passthrough
```bash
# Check GPU devices
docker exec genesis-puller-netbox lspci | grep -i vga

# Check Vulkan support
docker exec genesis-puller-netbox vulkaninfo --summary

# Check OpenCL support
docker exec genesis-puller-netbox clinfo
```

## Bitcoin Network Internal Configuration

The system is configured for Bitcoin Network Internal operations:

- **Network Type**: `Bitcoin_Network_Internal`
- **Project Type**: `CI_Pipeline_Object_Token`
- **Stake Key Format**: `BITCOIN_STAKE_[timestamp]_[identifier]`
- **Validation**: Hardware-based validation only

## CI Pipeline Object Token

All operations use CI Pipeline Object Token standards:

- **Token Format**: `CI_PIPELINE_[timestamp]_[identifier]`
- **Compute Elements**: GPU, CPU, Memory processing
- **Network Communication**: Docker container networking
- **Storage**: MongoDB with Redis caching

## Development Workflow

### 1. Local Development
```bash
# Activate Python environment
source venv/bin/activate

# Run Genesis Puller locally
dotnet run
```

### 2. Docker Development
```bash
# Build containers
docker-compose build

# Start development environment
docker-compose up

# Run with GPU support
docker-compose up --build --scale genesis-puller=1
```

### 3. Production Deployment
```bash
# Deploy to production
docker-compose -f docker-compose.yml -f docker-compose.prod.yml up -d

# Monitor services
docker-compose ps
docker-compose logs -f
```

## Troubleshooting

### Common Issues

1. **GPU Not Detected**
   ```bash
   # Check GPU passthrough
   docker exec genesis-puller-netbox ls -la /dev/dri
   
   # Check Vulkan runtime
   docker exec genesis-puller-netbox find /usr -name "vulkan*"
   ```

2. **Network Issues**
   ```bash
   # Check network configuration
   docker network ls
   docker network inspect gensis-puller_genesis-network
   
   # Test connectivity
   docker exec genesis-puller-netbox ping npm-network-box
   ```

3. **Container Not Starting**
   ```bash
   # Check container logs
   docker-compose logs genesis-puller
   
   # Check resource usage
   docker stats
   ```

### Debug Mode

Enable debug logging:
```bash
# Set debug environment
export DEBUG=true
export LOG_LEVEL=debug

# Run with debug
docker-compose up --build
```

## Security

### Network Security
- Isolated Docker network
- Bridge mode with custom subnet
- Port mapping only for required services

### Hardware Security
- Device passthrough validation
- GPU access control
- Memory protection

### Data Security
- Encrypted communication
- Secure key storage
- Access logging

## Performance

### GPU Acceleration
- Vulkan compute shaders
- OpenCL parallel processing
- Zero-copy memory operations

### Network Optimization
- Container-to-container communication
- Redis caching layer
- Connection pooling

### Resource Usage
- Minimal CPU overhead
- Efficient memory management
- GPU resource monitoring

## Monitoring

### Health Checks
```bash
# Check all services
curl http://localhost:8080/health
curl http://localhost:3001/health

# Check Docker health
docker-compose ps
docker stats
```

### Logs
```bash
# Application logs
docker-compose logs -f genesis-puller

# Network logs
docker-compose logs -f npm-network

# System logs
docker-compose logs -f
```

### Metrics
- GPU utilization
- Network throughput
- Memory usage
- Container performance

## Configuration Files

- `setup_environment.py` - Automated setup script
- `run_environment.py` - Environment runner
- `docker-compose.yml` - Docker service configuration
- `Dockerfile` - Container build configuration
- `requirements.txt` - Python dependencies
- `virtualbox.config` - VirtualBox runtime settings

## Support

For issues and questions:

1. Check the logs for error messages
2. Verify all prerequisites are installed
3. Ensure GPU drivers are up to date
4. Check Docker and Docker Compose versions
5. Validate network configuration

## License

This environment setup is part of the Genesis Puller project and follows the same licensing terms.
