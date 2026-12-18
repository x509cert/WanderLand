# Offline conversion only. Supply the three.min.js version linked in Wanderland.html.
param([Parameter(Mandatory)][string]$Three, [string]$Browser = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$temp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid()))
try {
    $source = Get-Content "$root\Wanderland.html" -Encoding utf8
    # More radial samples on the animals' silhouettes, including muzzles and paws.
    foreach ($i in 2079..2109+2169..2325) {
        $source[$i] = $source[$i].Replace('SphereGeometry(1,12,8)','SphereGeometry(1,20,14)').Replace(']),24)',']),40)').Replace(']),14)',']),24)')
    }
    $assets = New-Item -ItemType Directory -Force "$root\Assets"
    Copy-Item $Three "$temp\three.js"
    $page = @'
<body><script>window.onerror=(e,url,n,col,err)=>document.body.textContent='ERROR '+e+' '+n+' '+err?.stack</script>
<script src="three.js"></script><script>
const scene=new THREE.Scene(),campLighting=()=>{},boat=new THREE.Group(),paddle=new THREE.Group();
let fireParts;
const renderer={capabilities:{getMaxAnisotropy:()=>8}};
const C=h=>new THREE.Color(h);
THREE.ColorManagement.legacyMode=false;
'@
    $page += ($source[180..216] -join "`n").Insert(0,'</script>') + '<script>{'
    $page += $source[(380..425+883..1031+1110..1568+1971..1977+2070..2112+2169..2326+2988..3524+3896..3903+5442..5460+5475..5533+5681..5900+6320..6345 | ForEach-Object { $_-1 })] -join "`n"
    # Render paths at twice the density. ImageData uses physical rather than logical coordinates.
    $page = $page.Replace('cv.width=cv.height=S*4','cv.width=cv.height=S*8').Replace("const x=cv.getContext('2d');","const x=cv.getContext('2d');x.scale(2,2);")
    $page = $page.Replace('const grain=makeNoise(714)','const S=1024,grain=makeNoise(714)').Replace('const nz=makeNoise(777)','const S=1024,nz=makeNoise(777)')
    $page = $page.Replace('canvas.height=512','canvas.height=1024').Replace('rand=mulberry32(736);','rand=mulberry32(736);c.scale(2,2);')
    $page = $page.Replace('profile(rings,160)','profile(rings,224)').Replace('CapsuleGeometry(r,l,4,12)','CapsuleGeometry(r,l,6,18)')
    $page = $page.Replace('TP.fire=T(parts);','TP.fire=T(parts);fireParts=parts;')
    $page += "`nconst stars=[];`n" + ($source[(4995..5192+5199..5254)] -join "`n") + "`n"
    $page += (Get-Content "$PSScriptRoot\bake.js" -Raw) + '}</script></body>'
    Set-Content "$temp\export.html" $page -Encoding utf8
    $process = Start-Process $Browser -ArgumentList "--headless --disable-gpu --no-first-run --user-data-dir=`"$temp\profile`" --dump-dom `"$temp\export.html`"" -RedirectStandardOutput "$temp\result" -Wait -PassThru
    $html = [IO.File]::ReadAllText("$temp\result")
    if ($process.ExitCode -ne 0 -or !$html.Contains('BAKED:')) { throw $html.Substring(0,[Math]::Min(500,$html.Length)) }
    $zip = [IO.Compression.ZipFile]::Open("$temp\Models.zip",'Create')
    try {
        foreach ($match in [regex]::Matches($html,'BAKED:([\w.]+):([A-Za-z0-9+/=]+)')) {
            $name = $match.Groups[1].Value
            $bytes = [Convert]::FromBase64String($match.Groups[2].Value)
            if ($name.EndsWith('.png') -or $name -eq 'Stars.json') { [IO.File]::WriteAllBytes("$assets\$name",$bytes); continue }
            $stream = $zip.CreateEntry($name).Open()
            try { $stream.Write($bytes) } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    Copy-Item "$temp\Models.zip" $assets -Force
    $sounds = ('{'+($source[351..374] -join "`n")+'}') | ConvertFrom-Json -AsHashtable
    foreach ($name in $sounds.Keys) {
        $ext = if ($sounds[$name].StartsWith('UklG')) { 'wav' } else { 'mp3' }
        [IO.File]::WriteAllBytes("$assets\$name.$ext",[Convert]::FromBase64String($sounds[$name]))
    }
} finally {
    Remove-Item -LiteralPath $temp.FullName -Recurse -Force
}
