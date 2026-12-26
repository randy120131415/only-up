$ErrorActionPreference = "Stop"

# --- 路徑設定（對應本機實際 Unity 專案與 3D 房屋模型）---
$NEW_PROJ   = "C:\Users\user\only up"
$MODEL_OUT  = "$NEW_PROJ\Assets\Models\Modular"
$LOG_DIR    = "$NEW_PROJ\Logs"
$BLENDER    = "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe"
$UNITY      = "C:\Program Files\Unity\Hub\Editor\6000.4.11f1\Editor\Unity.exe"

$HOUSE_DIR  = "C:\Users\user\OneDrive\Desktop\房屋模型3D\01_House_019c85d9"
$HOUSE_OBJ  = "$HOUSE_DIR\House_019c85d9.obj"
$HOUSE_FBX  = "$MODEL_OUT\House_019c85d9_clean.fbx"

if (-not (Test-Path "$NEW_PROJ\ProjectSettings")) {
    throw "找不到有效的 Unity 專案（缺少 ProjectSettings）：$NEW_PROJ"
}

New-Item -ItemType Directory -Force -Path $MODEL_OUT, $LOG_DIR, "$NEW_PROJ\Assets\Editor" | Out-Null

# 1. 生成 8 個標準拼接模組 FBX
& $BLENDER --background --python-exit-code 1 --python "$NEW_PROJ\scripts\generate_modular_kit.py" -- $MODEL_OUT
if ($LASTEXITCODE -ne 0) { throw "Blender modular kit generation failed ($LASTEXITCODE)" }

# 2. 清理 House_019c85d9 並匯出 FBX
& $BLENDER --background --python-exit-code 1 --python "$NEW_PROJ\scripts\clean_house_model.py" -- $HOUSE_OBJ $HOUSE_FBX
if ($LASTEXITCODE -ne 0) { throw "Blender house cleanup failed ($LASTEXITCODE)" }

# 3. 批次匯入轉 Prefab + 生成測試塔場景
function Invoke-UnityBatch([string]$Method, [string]$LogPath) {
    $proc = Start-Process -FilePath $UNITY -ArgumentList @(
        "-batchmode", "-nographics",
        "-projectPath", "`"$NEW_PROJ`"",
        "-executeMethod", $Method,
        "-quit",
        "-logFile", "`"$LogPath`""
    ) -PassThru
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        throw "Unity batch '$Method' failed with exit code $($proc.ExitCode). Check $LogPath"
    }
}

Invoke-UnityBatch -Method "BuildTools.ImportModularKit"    -LogPath "$LOG_DIR\unity_import.log"
Invoke-UnityBatch -Method "BuildTools.GenerateSampleTower" -LogPath "$LOG_DIR\unity_tower.log"

# 4. 驗收 Log 與產出
Select-String -Path "$LOG_DIR\unity_import.log", "$LOG_DIR\unity_tower.log" -Pattern "error CS|Exception|Failed"
Get-ChildItem "$NEW_PROJ\Assets\Prefabs\Modular\*.prefab", "$NEW_PROJ\Assets\Scenes\SampleTower.unity" | Select-Object Name, Length
