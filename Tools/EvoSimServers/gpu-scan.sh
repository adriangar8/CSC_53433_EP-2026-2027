#!/usr/bin/env bash
# gpu-scan.sh - free GPU memory on every room machine (salles 30-36, DSI list), checked in parallel (~10 s).
#
#   ./gpu-scan.sh            table of all machines, most free GPU memory first
#   ./gpu-scan.sh --best     print only the best machine for JEV (nothing, exit 1, if none)
#
# Login: X_LOGIN from servers.local.env (next to this script), else your local user name.
# JEV (vLLM) asks for 90 % of the GPU, so a machine is usable only when its GPU is almost idle.
# "users" counts people logged in at the machine; machines with nobody there are preferred.
# List of machines: https://portail.polytechnique.edu/dsi/salles-informatiques/liste-des-ordinateurs

HERE=$(cd "$(dirname "$0")" && pwd)
X_LOGIN=""; DOMAIN=""
# shellcheck source=/dev/null
[ -f "$HERE/servers.local.env" ] && . "$HERE/servers.local.env"
LOGIN="${X_LOGIN:-$USER}"
DOMAIN="${DOMAIN:-polytechnique.fr}"
BEST=0
[ "${1:-}" = --best ] && BEST=1

ROOMS="
30 allemagne angleterre autriche belgique espagne finlande france groenland hollande hongrie irlande islande lituanie malte monaco pologne portugal roumanie suede
31 albatros autruche bengali coucou dindon epervier faisan gelinotte hibou harpie jabiru kamiche linotte loriol mouette nandou ombrette perdrix quetzal quiscale rouloul sitelle traquet urabu verdier
32 aerides barlia calanthe diuris encyclia epipactis gennaria habenaria isotria ipsea liparis lycaste malaxis neotinea oncidium ophrys orchis pleione pogonia serapias telipogon vanda vanilla xylobium zeuxine
33 ain allier ardennes carmor charente cher creuse dordogne doubs essonne finistere gironde indre jura landes loire manche marne mayenne morbihan moselle saone somme vendee vosges
34 ablette anchois anguille barbeau barbue baudroie brochet carrelet gardon gymnote labre lieu lotte mulet murene piranha raie requin rouget roussette saumon silure sole thon truite
35 acromion apophyse astragale atlas axis coccyx cote cubitus cuboide femur frontal humerus malleole metacarpe parietal perone phalange radius rotule sacrum sternum tarse temporal tibia xiphoide
36 bentley bugatti cadillac chrysler corvette ferrari fiat ford jaguar lada maserati mazda nissan niva peugeot pontiac porsche renault rolls rover royce simca skoda venturi volvo
"

# run on each machine: "gpu name,used MiB,total MiB,util %,users,install"
REMOTE='g=$(nvidia-smi --query-gpu=name,memory.used,memory.total,utilization.gpu --format=csv,noheader,nounits 2>/dev/null | head -n 1)
[ -n "$g" ] || g="none,0,0,0"
u=$(who | wc -l)
d=no; [ -x "/Data/$(id -un)/evosim/venv/bin/vllm" ] && d=yes
echo "$g,$u,$d"'

# prints: free usable(1/0) users host room name|free/total|util|users|install
scan_one() {
    local room=$1 host=$2 out name used total util users inst free usable
    out=$(ssh -n -o ConnectTimeout=5 -o BatchMode=yes -o StrictHostKeyChecking=accept-new -o LogLevel=ERROR \
        "$LOGIN@$host.$DOMAIN" "$REMOTE" 2> /dev/null | tail -n 1)
    if [ -z "$out" ]; then echo "-1 0 0 $host $room unreachable"; return; fi
    IFS=, read -r name used total util users inst <<< "$out"
    name=$(echo "$name" | sed 's/NVIDIA //; s/ Generation//; s/^ *//; s/ /_/g')
    used=${used// /}; total=${total// /}; util=${util// /}; users=${users// /}; inst=${inst// /}
    case "$used$total$users" in '' | *[!0-9]*) echo "-1 0 0 $host $room unreachable"; return ;; esac
    free=$((total - used))
    usable=0
    [ "$total" -gt 0 ] && [ $((free * 10)) -ge $((total * 9)) ] && usable=1
    echo "$free $usable $users $host $room $name|$free/$total|$util%|$users|$inst"
}
export -f scan_one
export LOGIN DOMAIN REMOTE

results=$(echo "$ROOMS" | awk 'NF { for (i = 2; i <= NF; i++) print $1, $i }' \
    | xargs -P 40 -n 2 bash -c 'scan_one "$0" "$1"' | sort -k1,1nr)

if [ "$BEST" = 1 ]; then
    # usable GPUs only; nobody logged in first, then most free memory
    best=$(echo "$results" | awk '$2 == 1' | sort -k3,3n -k1,1nr | head -n 1 | awk '{print $4}')
    [ -n "$best" ] || exit 1
    echo "$best"
    exit 0
fi

echo "$results" | awk '
    BEGIN { printf "%-11s %-5s %-16s %-13s %-5s %-6s %s\n", "host", "room", "gpu", "free/total", "util", "users", "your install" }
    $6 == "unreachable" { down = down " " $4; next }
    { split($6, f, "|"); gsub("_", " ", f[1])
      mark = ($2 == 1) ? "   <- usable for JEV" : ""
      printf "%-11s %-5s %-16s %-13s %-5s %-6s %s%s\n", $4, $5, f[1], f[2], f[3], f[4], f[5], mark }
    END { if (down != "") print "\nunreachable (off, or no ssh key):" down }'
