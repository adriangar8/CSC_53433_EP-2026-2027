# unity_env.sh - sourced by run_board.sh and run_night.sh: sets UNITY (the editor, $UNITY overrides), defines unity ARGS...,
# which launches it, KEEPAWAKE (a command prefix, maybe empty) and epoch_at HH:MM (today's time as epoch seconds).
# On WSL the editor is a Windows exe, so the paths after -projectPath and -logFile are made Windows paths.
if grep -qi microsoft /proc/version 2> /dev/null; then
    UNITY=${UNITY:-/mnt/c/Program Files/Unity/Hub/Editor/6000.3.9f1/Editor/Unity.exe}
    unity() {
        local a=() prev="" x
        for x in "$@"; do
            case $prev in -projectPath|-logFile) x=$(wslpath -w "$x") ;; esac
            a+=("$x"); prev=$x
        done
        "$UNITY" "${a[@]}"
    }
else
    UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.3.9f1/Unity.app/Contents/MacOS/Unity}
    unity() { "$UNITY" "$@"; }
fi

# Keep the machine awake: caffeinate on macOS, systemd-inhibit where it works (WSL: it may be refused, and it does not stop Windows sleeping).
KEEPAWAKE=()
if command -v caffeinate > /dev/null; then KEEPAWAKE=(caffeinate -dims)
elif systemd-inhibit --what=idle:sleep --why=probe true > /dev/null 2>&1; then KEEPAWAKE=(systemd-inhibit --what=idle:sleep --why="EvoSim batch")
else echo "warning: no keep-awake available, the machine may sleep during the run" >&2; fi

# epoch_at HH:MM: today at HH:MM as epoch seconds (GNU date, else BSD date)
epoch_at() {
    date -d "$(date +%Y-%m-%d) $1:00" +%s 2> /dev/null || date -j -f "%Y-%m-%d %H:%M:%S" "$(date +%Y-%m-%d) $1:00" +%s
}
