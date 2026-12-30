#!/bin/bash
# The command's settings, list and rules; nothing is installed or loaded.
cd "$(dirname "$0")/.." || exit 1
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
export GDPI_LIB=$PWD GDPI_ETC=$tmp/etc GDPI_RUN=$tmp/run GDPI_BREAK=$tmp/break LANG=C
bad=0; same() { if [[ $2 != "$3" ]]; then echo "FAIL $1: '$2' instead of '$3'"; bad=1; fi; }
. ./gdpi
same "defaults" "$(profile) $(dns) $(only_sites && echo blocked) $(block_quic && echo block)" "0 2 blocked block"
same "pasted" "$(normalize 'https://www.Example.com/path?q=1')" "example.com"
same "port" "$(normalize site.com:8080)" "site.com"
same "address inside" "$(normalize 'site.com/login?next=https://other.com')" "site.com"
same "idn" "$(normalize xn--bcher-kva.example)" "xn--bcher-kva.example"
for x in localhost abc 'site com' 'site.com" --x' -bad.com bad-.com a..com site.c $'site.com\nx.com' .. '' '$(id).com' '*.com'; do same "refused $x" "$(normalize "$x")" ""; done
save profile 3; save dns 4; save profile 5; same "saved" "$(profile) $(dns) $(wc -l < "$tmp/etc/settings")" "5 4 2"
printf 'profile=9\ndns=1;reboot\nsites=$(id)\n' > "$tmp/etc/settings"; same "broken settings" "$(profile) $(dns) $(only_sites && echo blocked)" "0 2 blocked"
# A Turkish locale, where it is there: "i" stays a letter.
if locale -a 2>/dev/null | grep -qi '^tr_TR\.utf-\?8$'; then same "Turkish locale" "$(LC_ALL=tr_TR.UTF-8 bash -c '. ./gdpi; normalize DISCORD.com')" "discord.com"; else echo "(Turkish locale not installed, not checked)"; fi
running() { false; }
sites add Example.org >/dev/null; sites add https://example.org/x >/dev/null; same "added" "$(hosts | grep -c '^example.org$')" 1
all=$(hosts | wc -l); sites group adult off >/dev/null; same "group off" "$(hosts | grep -c pornhub)" 0
sites group adult on >/dev/null; same "group on" "$(hosts | wc -l)" "$all"
same "two groups at once" "$( (sites group "chat games" off) >/dev/null 2>&1 && echo taken)" ""
sites remove example.org >/dev/null; same "removed" "$(hosts | grep -c '^example.org$')" 0
# A break: the engine stops and comes back; a new profile ends it at once.
did=; service() { did+="$1 "; }; systemctl() { :; }; systemd-run() { :; }
(pause 5) 2>/dev/null && { echo "FAIL break without an engine"; bad=1; }
running() { true; }; before=$(date +%s); pause 5; left=$(($(break_end) - before)); same "break" "$((left >= 300 && left <= 302)) $did" "1 stop "
running() { false; }; did=; resume; same "back from the break" "$did$(break_end)" "start "
did=; resume; same "no break, no start" "$did" ""
echo 99999999999 > "$tmp/break"; did=; choose profile 4 7 "${NAMES[@]}" >/dev/null; same "a profile ends the break" "$did$(break_end)" "start "
echo 99999999999 > "$tmp/break"; did=; choose dns 1 6 "${DNS_NAMES[@]}" >/dev/null; same "a DNS server does not" "$did$(break_end)" "99999999999"; rm "$tmp/break"
# The same list as the Windows app's.
if [[ -r ../src/EngineService.cs ]]; then
 windows=$(sed -n '/static SiteGroup\[\] Groups/,/}; } }/p' ../src/EngineService.cs | grep -o '"[a-z0-9.-]*\.[a-z]*"' | tr -d '"' | sort)
 same "same list as Windows" "$(lines sites.conf | cut -d' ' -f2 | sort)" "$windows"
fi
if ((EUID == 0)) && command -v nft >/dev/null; then
 for share in off on; do save share $share; for p in 0 1 2 3 4 5 6; do for d in 0 1 2 3 4 5; do save profile $p; save dns $d; rules | nft -c -f - || { echo "FAIL rules $p $d"; bad=1; }; done; done; done
else echo "(rules not checked: needs root and nft)"; fi
((bad)) || echo "PASS: gdpi"
exit $bad
