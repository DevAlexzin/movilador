# Alex Mobile 1.0.0 · DevAlexzin

Aplicación independiente para ver y controlar un Android desde Windows 10 u 11 con .NET Framework 4.8. Usa [scrcpy 5.1 de Genymobile](https://github.com/Genymobile/scrcpy/releases/tag/v5.1) y ADB. Esta versión admite Android. iPhone queda fuera de esta versión.

## Primer inicio

1. Instala **AlexMobile-Setup.exe** en tu cuenta o abre **AlexMobile.exe** directamente. Ambos están sin firma digital. Puedes comparar el resultado de `Get-FileHash .\AlexMobile-Setup.exe` en PowerShell con [SHA256SUMS.txt](SHA256SUMS.txt).
2. Pulsa **Instalar scrcpy + ADB**. Acepta la descarga desde GitHub. Alex Mobile comprueba el SHA-256 del paquete antes de extraerlo. En Ajustes puedes elegir la versión x86 del motor.
3. En el teléfono, habilita las opciones de desarrollador y la depuración USB. Conecta un cable de datos y autoriza solo un PC de confianza. Si el móvil sigue sin aparecer, revisa el controlador USB del fabricante y pulsa **Buscar**.
4. Selecciona el dispositivo y el perfil en Inicio. Pulsa **Iniciar pantalla**. Para cambiar parámetros de vídeo, detén y vuelve a abrir la sesión.

## Wi-Fi en Android 11 o posterior

Con ambos equipos en la misma red de confianza, activa **Depuración inalámbrica**. En el teléfono elige vincular con código. En **Conexión** escribe la IP y el puerto de vinculación junto con el código de seis cifras. Pulsa **Vincular**. Después usa la dirección y el puerto de la pantalla principal de depuración inalámbrica y pulsa **Conectar**. Los dos puertos suelen ser distintos. Desactiva la depuración cuando termines.

## Perfiles y controles

- **Vídeo y audio** permite ajustar el límite de FPS, tamaño máximo, tasa de bits y códec. El rendimiento depende del teléfono. El audio requiere Android 11 o posterior y algunas apps lo bloquean.
- **Controles** permite usar teclado y ratón UHID si son compatibles. En modo normal, el clic toca y el arrastre desliza.
- En **Mapeador**, captura la pantalla, marca un punto, elige una letra o número y guarda el gesto. Activa el mapeador en Controles. Vuelve a capturar si giras el teléfono. Solo se procesan teclas asignadas con la ventana de scrcpy en primer plano. Cada pulsación produce un toque o deslizamiento discreto. La sensibilidad ajusta la distancia del deslizamiento. No hay joystick continuo. Respeta las reglas de cada juego.
- **Ajustes** incluye tema claro u oscuro, portada local y comprobación manual de versiones publicadas en este repositorio. Al iniciar sin portada local se intenta descargar la imagen del menú desde cdn.imagetourls.com. Si falla se muestra el diseño rojo con la A.
- **Registros** permite revisar los errores. Antes de compartir registros revisa si contienen identificadores o direcciones de red.

El desinstalador conserva el motor, la portada y los perfiles en `%LOCALAPPDATA%\DevAlexzin\AlexMobile`. El motor se descarga de su proyecto original bajo [sus propias licencias](https://github.com/Genymobile/scrcpy/tree/v5.1).

## Compilación y pruebas

En Linux con Bash, Mono (mcs, WinForms, libgdiplus), NSIS 3 y sha256sum, ejecuta desde esta carpeta

```sh
./build.sh
xvfb-run -a ./test.sh
# Para probar también los dos ZIP oficiales de scrcpy 5.1
xvfb-run -a ./test.sh /ruta/scrcpy-win32-v5.1.zip /ruta/scrcpy-win64-v5.1.zip
```

Las pruebas comprueban argumentos, lectura de dispositivos simulados, perfiles, gestos, rechazo de paquetes alterados y navegación. La captura se tomó con Mono. Quedan pendientes las pruebas nativas de instalación, vídeo, audio y control con Windows y un móvil físico.
