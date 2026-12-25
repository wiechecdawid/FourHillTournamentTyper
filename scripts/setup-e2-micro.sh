#!/usr/bin/env bash
set -euo pipefail

DEPLOY_USER="${1:-${SUDO_USER:-$USER}}"
APP_DIR="/opt/four-hill-typer"

echo "=== Bootstrapping e2-micro for FourHillTournamentTyper (user: ${DEPLOY_USER}) ==="

# 1. Ensure curl and ca-certificates are installed
if ! command -v curl >/dev/null 2>&1; then
  echo "Installing ca-certificates and curl..."
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq ca-certificates curl
fi

# 2. Configure swapfile safely sized for the 10 GB disk if no swap is active
if [ -z "$(swapon --show --noheadings 2>/dev/null || true)" ]; then
  AVAIL_KB=$(df -Pk / | awk 'NR==2 {print $4}')
  SWAP_SIZE=""
  if [ "${AVAIL_KB}" -ge 3145728 ]; then
    SWAP_SIZE="1G"
    SWAP_MB=1024
  elif [ "${AVAIL_KB}" -ge 1572864 ]; then
    SWAP_SIZE="512M"
    SWAP_MB=512
  else
    echo "Low disk space (${AVAIL_KB} KB free); skipping swapfile creation."
  fi

  if [ -n "${SWAP_SIZE}" ]; then
    if [ ! -f /swapfile ]; then
      echo "Creating ${SWAP_SIZE} /swapfile..."
      fallocate -l "${SWAP_SIZE}" /swapfile || dd if=/dev/zero of=/swapfile bs=1M count="${SWAP_MB}"
      chmod 600 /swapfile
      mkswap /swapfile
    fi
    swapon /swapfile
    if ! grep -q '^/swapfile ' /etc/fstab; then
      echo '/swapfile none swap sw 0 0' >> /etc/fstab
    fi
    sysctl -w vm.swappiness=10 >/dev/null
    echo 'vm.swappiness=10' > /etc/sysctl.d/99-swappiness.conf
  fi
else
  echo "Swap already active; skipping."
fi

# 3. Install Docker Engine + Compose plugin (with Debian 13 Trixie fallback to Debian packages)
if ! command -v docker >/dev/null 2>&1; then
  echo "Installing Docker Engine..."
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq ca-certificates curl
  if ! (curl -fsSL https://get.docker.com | sh); then
    echo "get.docker.com failed; falling back to distro Docker packages..."
    rm -f /etc/apt/sources.list.d/docker*
    apt-get update -qq
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq docker.io docker-cli docker-compose
  fi
  systemctl enable --now docker
else
  echo "Docker already installed; ensuring service is running."
  systemctl enable --now docker || true
fi

# 4. Ensure deploy user can manage Docker and owns app directory
if id "${DEPLOY_USER}" >/dev/null 2>&1; then
  usermod -aG docker "${DEPLOY_USER}" || true
fi

mkdir -p "${APP_DIR}"
if id "${DEPLOY_USER}" >/dev/null 2>&1; then
  chown -R "${DEPLOY_USER}:${DEPLOY_USER}" "${APP_DIR}"
fi

echo "=== Bootstrap complete ==="
