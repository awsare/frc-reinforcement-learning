# Listens to every take with the speech recognizer built into Windows and writes how well each matched its line.
#   powershell -File check.ps1 -Folder <takes> -Lines <lines.tsv> -Out <scores.tsv> [-Part 0 -Parts 4]
# The recognizer picks from all lines at once, so a garbled take matches the wrong line or nothing.
param([string]$Folder, [string]$Lines, [string]$Out, [int]$Part = 0, [int]$Parts = 1)
Add-Type -AssemblyName System.Speech
$engine = New-Object System.Speech.Recognition.SpeechRecognitionEngine ([Globalization.CultureInfo]'en-US')
$texts = @{}
foreach ($row in Get-Content $Lines -Encoding UTF8) { $c = $row -split "`t"; $texts[$c[0]] = $c[1] }
$choices = New-Object System.Speech.Recognition.Choices
foreach ($t in ($texts.Values | Sort-Object -Unique)) {
  $choices.Add((New-Object System.Speech.Recognition.SemanticResultValue ($t -replace "[^A-Za-z' ]", ' ' -replace ' +', ' ').Trim(), $t).ToGrammarBuilder())
}
$builder = New-Object System.Speech.Recognition.GrammarBuilder; $builder.Culture = 'en-US'; $builder.Append($choices)
$engine.LoadGrammar((New-Object System.Speech.Recognition.Grammar $builder))
$i = 0
$result = foreach ($f in Get-ChildItem $Folder -Filter *.wav | Sort-Object Name) {
  if (($i++ % $Parts) -ne $Part) { continue }
  $id = $f.BaseName -replace '~\d+$', ''
  $engine.SetInputToWaveFile($f.FullName)
  $r = $null; try { $r = $engine.Recognize() } catch {}
  $heard = if ($r) { $r.Semantics.Value } else { '' }
  "{0}`t{1:0.000}`t{2}`t{3}" -f $f.Name, $(if ($r) { $r.Confidence } else { 0 }), $(if ($heard -eq $texts[$id]) { 'match' } else { 'other' }), $heard
}
$result | Out-File $Out -Encoding utf8
