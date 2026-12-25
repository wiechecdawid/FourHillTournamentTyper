#!/usr/bin/env bash
set -euo pipefail

DEPLOY_USER="${1:-${SUDO_USER:-$USER}}"
APP_DIR="/opt/four-hill-typer"

echo "=== Bootstrapping e2-micro for FourHillTournamentTyper (user: ${DEPLOY_USER}) ==="

# 1. Configure 1 GB swapfile if no swap is active (protects 1 GB e2-micro from OS update spikes)
if [ -z "$(swapon --show --noheadings 2>/dev/null || true)" ]; then
  if [ ! -f /swapfile ]; then
    echo "Creating 1 GB /swapfile..."
    fallocate -l 1G /swapfile || dd if=/dev/zero of=/swapfile bs=1M count=1024
    chmod 600 /swapfile
    mkswap /swapfile
  fi
  swapon /swapfile
  if ! grep -q '^/swapfile ' /etc/fstab; then
    echo '/swapfile none swap sw 0 0' >> /etc/fstab
  fi
  sysctl -w vm.swappiness=10 >/dev/null
  echo 'vm.swappiness=10' > /etc/sysctl.d/99-swappiness.conf
else
  echo "Swap already active; skipping."
fi

# 2. Install Docker Engine + Compose plugin if missing
if ! command -v docker >/dev/null 2>&1; then
  echo "Installing Docker Engine..."
  apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq ca-certificates curl
  curl -fsSL https://get.docker.com | sh
  systemctl enable --now docker
else
  echo "Docker already installed; ensuring service is running."
  systemctl enable --now docker || true
fi

# 3. Ensure deploy user can manage Docker and owns app directory
if id "${DEPLOY_USER}" >/dev/null 2>&1; then
  usermod -aG docker "${DEPLOY_USER}" || true
fi

mkdir -p "${APP_DIR}"
if id "${DEPLOY_USER}" >/dev/null 2>&1; then
  chown -R "${DEPLOY_USER}:${DEPLOY_USER}" "${APP_DIR}"
fi

echo "=== Bootstrap complete ==="
