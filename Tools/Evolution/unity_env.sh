# unity_env.sh - sourced by run_board.sh and run_night.sh: sets UNITY (the editor, $UNITY overrides) and defines unity ARGS...,
# which launches it. On WSL the editor is a Windows exe, so the paths after -projectPath and -logFile are made Windows paths.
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
