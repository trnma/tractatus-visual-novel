# Records the voice-over with Piper (offline neural TTS) into dist\voice\<key>.mp3.
# Needs tools\piper\piper.exe, tools\voices\*.onnx and tools\ffmpeg\ffmpeg.exe (see README).
# The Piper 2023.11.14-2 Windows build rejects multi-character phonemes: delete the keys "aɪ","aʊ","ɔɪ","eɪ","oʊ" from
# phoneme_id_map in en_GB-northern_english_male-medium.onnx.json before the first run.
# Only pages without a recording are generated, so re-running after a text edit is quick.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Set-Location $root
$work = "voice_build"; $wav = "$work\wav"; $out = "dist\voice"
New-Item -ItemType Directory -Force $wav, $out | Out-Null
& dist\Tractatus.exe --voicelist "$work\list.txt" | Out-Null
Start-Sleep -Milliseconds 300

$voices = @{
    a = @{ model = "tools\voices\en_GB-northern_english_male-medium.onnx"; args = @("--length_scale", "1.0", "--sentence_silence", "0.25") }   # Anton
    b = @{ model = "tools\voices\en_GB-cori-high.onnx";                     args = @("--length_scale", "1.1", "--sentence_silence", "0.45") }   # the book
}
$lines = Get-Content "$work\list.txt" -Encoding UTF8 | Where-Object { $_ }
foreach ($v in $voices.Keys) {
    $jobs = foreach ($l in $lines) {
        $k, $who, $text = $l -split "`t", 3
        if ($who -ne $v -or (Test-Path "$out\$k.mp3")) { continue }
        @{ text = $text; output_file = (Resolve-Path $wav).Path + "\$k.wav" } | ConvertTo-Json -Compress
    }
    if (-not $jobs) { continue }
    "voice $v : $(@($jobs).Count) pages"
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [IO.File]::WriteAllLines("$root\$work\jobs_$v.jsonl", [string[]]$jobs, $utf8)
    cmd /c "tools\piper\piper.exe -m $($voices[$v].model) $($voices[$v].args -join ' ') --json-input < $work\jobs_$v.jsonl > nul 2>&1"
}
foreach ($f in Get-ChildItem "$wav\*.wav") {
    & tools\ffmpeg\ffmpeg.exe -loglevel error -y -i $f.FullName -af "silenceremove=start_periods=1:start_threshold=-50dB,areverse,silenceremove=start_periods=1:start_threshold=-50dB,areverse,apad=pad_dur=0.25" -ac 1 -ar 22050 -b:a 40k "$out\$($f.BaseName).mp3"
    if ($LASTEXITCODE -eq 0) { Remove-Item $f.FullName }
}
$n = (Get-ChildItem "$out\*.mp3").Count
$mb = [math]::Round(((Get-ChildItem "$out\*.mp3" | Measure-Object Length -Sum).Sum) / 1MB, 1)
"recorded pages: $n of $($lines.Count)   ($mb MB)"
