#!/bin/bash

# ContentConverter Build Script
# This script runs Unity in batch mode to convert a .unitypackage into Addressable AssetBundles

# ============================================
# Configuration
# ============================================

# Path to Unity Editor (adjust this to your Unity installation)
UNITY_PATH="/opt/Unity-6000.2.10f1/Editor/Unity"  # Default Unity path on Linux
# Alternative paths you might need to check:
# UNITY_PATH="$HOME/Unity/Hub/Editor/2022.3.XX/Editor/Unity"
# UNITY_PATH="/opt/unity/Editor/Unity"#

# Project path (this script's directory)
PROJECT_PATH="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# Input files (update these paths as needed)
PACKAGE_PATH="$1"  # Path to .unitypackage file
ASSET_ID="$2"      # Asset ID (GUID)
BUILD_TARGET="${3:-Windows}"  # Build target (Windows, Linux, Android, etc.)

# Convert build target to Unity's expected format for command line
get_unity_build_target() {
    case "${1,,}" in  # Convert to lowercase for comparison
        windows|standalonewindows|standalonewindows64|win64)
            echo "Win64"
            ;;
        linux|linux64|standalonelinux|standalonelinux64)
            echo "Linux64"
            ;;
        macos|osx|standaloneosx)
            echo "OSXUniversal"
            ;;
        android)
            echo "Android"
            ;;
        ios)
            echo "iOS"
            ;;
        webgl)
            echo "WebGL"
            ;;
        *)
            echo "Win64"
            ;;
    esac
}

UNITY_BUILD_TARGET=$(get_unity_build_target "$BUILD_TARGET")

# Log file
LOG_FILE="$PROJECT_PATH/build.log"

# ============================================
# Validation
# ============================================

echo "=== ContentConverter Build Script ==="
echo "Project: $PROJECT_PATH"
echo "Package: $PACKAGE_PATH"
echo "Asset ID: $ASSET_ID"
echo "Build Target: $BUILD_TARGET"
echo "Unity Build Target: $UNITY_BUILD_TARGET"
echo "Log File: $LOG_FILE"
echo ""

# Check if Unity exists
if [ ! -f "$UNITY_PATH" ] && [ ! -x "$(command -v unity-editor)" ]; then
    echo "ERROR: Unity not found at $UNITY_PATH"
    echo "Please update UNITY_PATH in this script to point to your Unity installation."
    echo ""
    echo "Common Unity paths on Linux:"
    echo "  - /usr/bin/unity-editor"
    echo "  - ~/Unity/Hub/Editor/2022.3.XX/Editor/Unity"
    echo "  - /opt/unity/Editor/Unity"
    exit 1
fi

# Check if package file exists
if [ -z "$PACKAGE_PATH" ] || [ ! -f "$PACKAGE_PATH" ]; then
    echo "ERROR: Package file not found: $PACKAGE_PATH"
    echo ""
    echo "Usage: $0 <package_path> <asset_id> [build_target]"
    echo "Example: $0 /path/to/asset.unitypackage 7b02269f-8cdc-41a1-ad9e-76e7f0a3e9c8 Windows"
    exit 1
fi

# Check if Asset ID is provided
if [ -z "$ASSET_ID" ]; then
    echo "ERROR: Asset ID is required"
    echo ""
    echo "Usage: $0 <package_path> <asset_id> [build_target]"
    echo "Example: $0 /path/to/asset.unitypackage 7b02269f-8cdc-41a1-ad9e-76e7f0a3e9c8 Windows"
    exit 1
fi

# ============================================
# Execute Unity Batch Mode
# ============================================

echo "Starting Unity in batch mode..."
echo "This may take several minutes..."
echo ""

"$UNITY_PATH" \
    -quit \
    -batchmode \
    -projectPath "$PROJECT_PATH" \
    -buildTarget "$UNITY_BUILD_TARGET" \
    -executeMethod ContentConverter.Execute \
    -packagePath "$PACKAGE_PATH" \
    -assetId "$ASSET_ID" \
    -targetPlatform "$BUILD_TARGET" \
    -logFile "$LOG_FILE"

# ============================================
# Check Results
# ============================================

UNITY_EXIT_CODE=$?

echo ""
echo "==================================="
echo "Unity process finished with exit code: $UNITY_EXIT_CODE"
echo "==================================="
echo ""

if [ $UNITY_EXIT_CODE -eq 0 ]; then
    echo "✓ Build completed successfully!"
    echo ""
    echo "Output location:"
    echo "  ServerData/: $PROJECT_PATH/ServerData/"
    echo ""
    echo "Recent log entries:"
    tail -n 20 "$LOG_FILE"
else
    echo "✗ Build FAILED!"
    echo ""
    echo "Check the log file for details:"
    echo "  $LOG_FILE"
    echo ""
    echo "Last 50 lines of log:"
    tail -n 50 "$LOG_FILE"
fi

exit $UNITY_EXIT_CODE
