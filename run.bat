@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

if not exist ".env" (
    if exist ".env.example" (
        echo [*] Khong tim thay .env - tu dong tao tu .env.example - cau hinh local demo...
        copy /Y ".env.example" ".env" >nul
    ) else (
        echo [LOI] Khong tim thay file .env hoac .env.example tai thu muc goc!
        pause
        exit /b 1
    )
)

set "GATEWAY_PORT=8080"
set "SWAGGER_PORT=8090"
set "GRAFANA_PORT=3000"
set "PROMETHEUS_PORT=9090"
set "RABBITMQ_MGMT_PORT=15672"
set "ZALOPAY_CALLBACK_URL="
for /f "usebackq tokens=1,* delims==" %%A in (".env") do (
    if /i "%%A"=="GATEWAY_PORT" set "GATEWAY_PORT=%%B"
    if /i "%%A"=="SWAGGER_PORT" set "SWAGGER_PORT=%%B"
    if /i "%%A"=="GRAFANA_PORT" set "GRAFANA_PORT=%%B"
    if /i "%%A"=="PROMETHEUS_PORT" set "PROMETHEUS_PORT=%%B"
    if /i "%%A"=="RABBITMQ_MGMT_PORT" set "RABBITMQ_MGMT_PORT=%%B"
    if /i "%%A"=="ZALOPAY_CALLBACK_URL" set "ZALOPAY_CALLBACK_URL=%%B"
)
set "GATEWAY_PORT=%GATEWAY_PORT:"=%"
set "GATEWAY_PORT=%GATEWAY_PORT: =%"
set "SWAGGER_PORT=%SWAGGER_PORT:"=%"
set "SWAGGER_PORT=%SWAGGER_PORT: =%"
set "GRAFANA_PORT=%GRAFANA_PORT:"=%"
set "GRAFANA_PORT=%GRAFANA_PORT: =%"
set "PROMETHEUS_PORT=%PROMETHEUS_PORT:"=%"
set "PROMETHEUS_PORT=%PROMETHEUS_PORT: =%"
set "RABBITMQ_MGMT_PORT=%RABBITMQ_MGMT_PORT:"=%"
set "RABBITMQ_MGMT_PORT=%RABBITMQ_MGMT_PORT: =%"
set "ZALOPAY_CALLBACK_URL=%ZALOPAY_CALLBACK_URL:"=%"
set "ZALOPAY_CALLBACK_URL=%ZALOPAY_CALLBACK_URL: =%"

set "NGROK_DOMAIN="
if not "%ZALOPAY_CALLBACK_URL%"=="" (
    for /f "tokens=2 delims=/" %%D in ("%ZALOPAY_CALLBACK_URL%") do set "NGROK_DOMAIN=%%D"
)

docker info >nul 2>&1
if errorlevel 1 (
    echo [LOI] Docker Desktop chua duoc bat. Hay mo Docker Desktop roi chay lai!
    pause
    exit /b 1
)

:MENU
cls
echo ============================================================
echo          SOA P2P MARKETPLACE - DEMO LAUNCHER (v2)
echo ============================================================
echo   [1] Chay chuong trinh + Ngrok (giu nguyen data)
echo   [2] Reset toan bo data ^& chay sach de demo + Ngrok
echo   [3] Rebuild image (--build) + Reset data ^& chay + Ngrok
echo   [0] Thoat
echo ============================================================
set /p "CHOICE=Chon chuc nang (1 / 2 / 3 / 0): "

if "%CHOICE%"=="1" goto START_NORMAL
if "%CHOICE%"=="2" goto RESET_DEMO
if "%CHOICE%"=="3" goto REBUILD_RESET_DEMO
if "%CHOICE%"=="0" exit /b 0
goto MENU

:START_NORMAL
echo.
echo [*] Dang khoi dong he thong...
docker compose up -d
if errorlevel 1 (
    echo [CANH BAO] Co container khoi dong cham, thu lai lan 2 sau 5 giay...
    timeout /t 5 /nobreak >nul
    docker compose up -d
    if errorlevel 1 goto FAIL
)
goto WAIT_READY

:RESET_DEMO
echo.
set /p "CONFIRM=Xac nhan xoa toan bo DB volume va seed lai tu dau? (Y/N): "
if /i not "%CONFIRM%"=="Y" goto MENU
echo.
echo [*] Dang dung va xoa sach volume data cu...
docker compose down -v --remove-orphans
if errorlevel 1 goto FAIL
echo.
echo [*] Dang khoi dong lai he thong va tu dong seed data demo...
docker compose up -d
if errorlevel 1 (
    echo [CANH BAO] Co container khoi dong cham, thu lai lan 2 sau 5 giay...
    timeout /t 5 /nobreak >nul
    docker compose up -d
    if errorlevel 1 goto FAIL
)
goto WAIT_READY

:REBUILD_RESET_DEMO
echo.
set /p "CONFIRM=Xac nhan xoa toan bo DB volume va REBUILD toan bo Docker image? (Y/N): "
if /i not "%CONFIRM%"=="Y" goto MENU
echo.
echo [*] Dang dung va xoa sach volume data cu...
docker compose down -v --remove-orphans
if errorlevel 1 goto FAIL
echo.
echo [*] Dang build lai image moi va khoi dong he thong...
docker compose up -d --build
if errorlevel 1 (
    echo [CANH BAO] Co container khoi dong cham, thu lai lan 2 sau 5 giay...
    timeout /t 5 /nobreak >nul
    docker compose up -d
    if errorlevel 1 goto FAIL
)
goto WAIT_READY

:WAIT_READY
echo.
echo [*] Dang cho Gateway san sang tai http://localhost:%GATEWAY_PORT%/health/ready ...
set /a RETRY=0

:POLL_LOOP
set /a RETRY+=1
set "HTTP_CODE=000"
for /f %%S in ('curl.exe -s -o NUL -w "%%{http_code}" http://localhost:%GATEWAY_PORT%/health/ready 2^>nul') do set "HTTP_CODE=%%S"
if "%HTTP_CODE%"=="200" goto WAIT_SEEDS
if %RETRY% GEQ 90 (
    echo.
    echo [CANH BAO] Cho qua 3 phut nhung Gateway chua tra 200. Kiem tra lai bang "docker compose ps".
    goto START_NGROK
)
timeout /t 2 /nobreak >nul
goto POLL_LOOP

:WAIT_SEEDS
echo [OK] Gateway da san sang! Dang cho seed jobs (inventory-seed / wallet-seed) hoan tat...
set /a SEED_RETRY=0

:SEED_LOOP
set /a SEED_RETRY+=1
set "SEEDS_RUNNING=0"
for /f %%R in ('docker compose ps --status running --services 2^>nul ^| findstr /i /r "^inventory-seed$ ^wallet-seed$"') do set "SEEDS_RUNNING=1"
if "%SEEDS_RUNNING%"=="0" goto READY
if %SEED_RETRY% GEQ 30 (
    echo [CANH BAO] Seed job chay qua lau, tiep tuc mo demo. Kiem tra log bang "docker compose logs inventory-seed wallet-seed".
    goto START_NGROK
)
timeout /t 2 /nobreak >nul
goto SEED_LOOP

:READY
echo [OK] He thong va du lieu demo da san sang!

:START_NGROK
where ngrok >nul 2>&1
if errorlevel 1 (
    echo [CANH BAO] Khong tim thay "ngrok" trong PATH. Hay bat ngrok thu cong: ngrok http %GATEWAY_PORT%
    goto SHOW_INFO
)

tasklist /FI "IMAGENAME eq ngrok.exe" 2>nul | find /I "ngrok.exe" >nul
if not errorlevel 1 (
    echo [OK] Ngrok dang chay san, khong mo them cua so moi.
    goto SHOW_INFO
)

echo [*] Dang mo Ngrok trong cua so rieng cho cong %GATEWAY_PORT%...
if not "%NGROK_DOMAIN%"=="" (
    echo %NGROK_DOMAIN% | findstr /i "ngrok" >nul
    if not errorlevel 1 (
        start "Ngrok Tunnel" cmd /k ngrok http --domain=%NGROK_DOMAIN% %GATEWAY_PORT%
        goto SHOW_INFO
    )
)
start "Ngrok Tunnel" cmd /k ngrok http %GATEWAY_PORT%

:SHOW_INFO
echo.
echo ============================================================
echo   Web Demo      : http://localhost:%GATEWAY_PORT%
echo   Swagger UI    : http://127.0.0.1:%SWAGGER_PORT%
echo   Grafana       : http://127.0.0.1:%GRAFANA_PORT%
echo   Prometheus    : http://127.0.0.1:%PROMETHEUS_PORT%
echo   RabbitMQ UI   : http://127.0.0.1:%RABBITMQ_MGMT_PORT%
if not "%NGROK_DOMAIN%"=="" echo   Ngrok Domain  : https://%NGROK_DOMAIN%
echo   Ngrok Inspect : http://127.0.0.1:4040
echo ============================================================
echo   Demo Admin    : admin@marketplace.local (PlatformAdmin)
echo   Demo CS       : cs@marketplace.local (CS)
echo   Demo Players  : seller / buyer / buyer.full @marketplace.local
echo ============================================================
echo.
start "" "http://localhost:%GATEWAY_PORT%"
pause
exit /b 0

:FAIL
echo.
echo [LOI] Khoi dong that bai. Kiem tra log o tren hoac chay "docker compose logs".
pause
exit /b 1