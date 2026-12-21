#!/usr/bin/env bash
# Prepare a fresh Ubuntu 24.04 server (an Oracle Always Free Arm VM, or any other) for LifeHub.
# Run it from the clone, as your normal user (it uses sudo):
#
#   git clone https://github.com/griffinMcConaha/LifeHub.git lifehub
#   lifehub/deploy/server-setup.sh                 # add --auto-update for nightly updates
#
# What it does, and it's safe to run again:
#   - installs security updates now, and turns on automatic security updates
#   - installs Docker from Docker's own apt repository, with log rotation
#   - opens TCP 80/443 and UDP 443 in the host firewall (Oracle's images block them)
#   - adds a 2 GB swap file if the server has none
#   - creates deploy/.env from the example and deploy/secrets/ with a new Postgres password
#     and an empty file for every optional secret (empty = that feature is off)
#   - with --auto-update: a systemd timer that runs deploy/update.sh nightly
#
# It never opens other ports, never edits a secret that already exists, and never starts LifeHub.
set -euo pipefail
deploy_dir=$(cd "$(dirname "$0")" && pwd)
auto_update=false
for arg in "$@"; do
  case "$arg" in
    --auto-update) auto_update=true ;;
    *) echo "usage: deploy/server-setup.sh [--auto-update]" >&2; exit 2 ;;
  esac
done
say() { printf '\n== %s\n' "$*"; }

[[ $EUID -ne 0 ]] || { echo "run this as your normal user, not root (it uses sudo)" >&2; exit 2; }
. /etc/os-release
[[ "${ID:-}" == ubuntu ]] || { echo "written for Ubuntu (found ${PRETTY_NAME:-unknown}); see deploy/README.md to do it by hand" >&2; exit 2; }
export DEBIAN_FRONTEND=noninteractive

say "Security updates"
sudo apt-get update -q
sudo apt-get upgrade -y -q
echo iptables-persistent iptables-persistent/autosave_v4 boolean true | sudo debconf-set-selections
echo iptables-persistent iptables-persistent/autosave_v6 boolean true | sudo debconf-set-selections
sudo apt-get install -y -q ca-certificates curl git unattended-upgrades iptables-persistent
printf 'APT::Periodic::Update-Package-Lists "1";\nAPT::Periodic::Unattended-Upgrade "1";\n' |
  sudo tee /etc/apt/apt.conf.d/20auto-upgrades >/dev/null

say "Docker"
if ! command -v docker >/dev/null || ! docker compose version >/dev/null 2>&1; then
  sudo install -m 0755 -d /etc/apt/keyrings
  sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  sudo chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu ${VERSION_CODENAME} stable" |
    sudo tee /etc/apt/sources.list.d/docker.list >/dev/null
  sudo apt-get update -q
  sudo apt-get install -y -q docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi
if [[ ! -f /etc/docker/daemon.json ]]; then
  # The "local" log driver rotates logs, so container logs can't fill the disk.
  echo '{ "log-driver": "local" }' | sudo tee /etc/docker/daemon.json >/dev/null
  sudo systemctl restart docker
fi
sudo systemctl enable --now docker >/dev/null
if ! id -nG "$USER" | grep -qw docker; then
  sudo usermod -aG docker "$USER"
  relogin=true
fi

say "Firewall: HTTPS in, nothing else new"
open_port() { # proto port
  sudo iptables -C INPUT -p "$1" --dport "$2" -m state --state NEW -j ACCEPT 2>/dev/null && return
  # Insert above Oracle's catch-all REJECT rule if there is one.
  local line
  line=$(sudo iptables -L INPUT --line-numbers -n | awk '$2 == "REJECT" { print $1; exit }')
  if [[ -n "$line" ]]; then
    sudo iptables -I INPUT "$line" -p "$1" --dport "$2" -m state --state NEW -j ACCEPT
  else
    sudo iptables -A INPUT -p "$1" --dport "$2" -m state --state NEW -j ACCEPT
  fi
}
open_port tcp 80
open_port tcp 443
open_port udp 443
sudo netfilter-persistent save >/dev/null

say "Swap"
if [[ -z "$(swapon --show --noheadings)" ]]; then
  sudo fallocate -l 2G /swapfile
  sudo chmod 600 /swapfile
  sudo mkswap /swapfile >/dev/null
  sudo swapon /swapfile
  grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab >/dev/null
  echo "added a 2 GB swap file"
else
  echo "swap already on"
fi

say "LifeHub settings and secrets (git-ignored)"
cd "$deploy_dir"
if [[ ! -f .env ]]; then
  cp .env.example .env
  chmod 600 .env
  new_env=true
fi
mkdir -p secrets rclone backups
chmod 700 secrets rclone
if [[ ! -s secrets/postgres_password ]]; then
  openssl rand -base64 32 | tr -d '/+=\n' > secrets/postgres_password
  echo "made a new Postgres password"
fi
for name in discogs_token tmdb_token finance_key ntfy_token smtp_password spotify_client_secret steam_api_key mail_app_password itad_api_key ebay_client_secret; do
  [[ -e "secrets/$name" ]] || : > "secrets/$name"
done
chmod 600 secrets/*

if $auto_update; then
  say "Nightly updates"
  tz=$(grep -E '^TZ=' .env | tail -1 | cut -d= -f2- || true)
  tz=${tz:-UTC}
  sed -e "s|@USER@|$USER|" -e "s|@DEPLOY_DIR@|$deploy_dir|" systemd/lifehub-update.service |
    sudo tee /etc/systemd/system/lifehub-update.service >/dev/null
  sed -e "s|@TZ@|$tz|" systemd/lifehub-update.timer |
    sudo tee /etc/systemd/system/lifehub-update.timer >/dev/null
  sudo systemctl daemon-reload
  sudo systemctl enable --now lifehub-update.timer
  echo "deploy/update.sh runs nightly at 04:30 $tz (systemctl list-timers lifehub-update)"
fi

say "Next"
[[ -n "${new_env:-}" ]] && echo "- Fill in deploy/.env: LIFEHUB_DOMAIN, ACME_EMAIL, TZ, and LIFEHUB_IMAGE/BACKUP_IMAGE to skip building."
echo "- Put any tokens you have in deploy/secrets/ (see deploy/README.md, step 3)."
[[ -n "${relogin:-}" ]] && echo "- Log out and back in once, so your user can run docker."
echo "- Then: deploy/update.sh   (first start), and open https://<your domain>/setup"
