# Alex Mobile 1.5.23 · DevAlexzin

Aplicación independiente para ver y controlar un Android desde Windows 10 u 11 con .NET Framework 4.8. Usa [scrcpy 5.1 de Genymobile](https://github.com/Genymobile/scrcpy/releases/tag/v5.1) y ADB. El [motor USB incluido](native/README.md) para iOS 27 combina un visor de Alex Mobile, bibliotecas de iPhone Link y FFmpeg. Entre las alternativas se incluye [iMirror preview 1](https://github.com/phh235/iphone-mirror-windows/releases/tag/v0.1.0-preview.1), aplicación externa para Windows x64.

## Editor y cámara

1. Con el móvil conectado y el juego en la orientación deseada, abre **Mapeador**. Elige Android o iPhone y pulsa **Capturar pantalla**. Para Android hazlo antes de iniciar scrcpy. Para iPhone abre el visor USB o conecta WDA si utilizas otro receptor. Las capturas quedan en memoria.
2. En **Editor visual**, haz clic en la captura para crear un círculo. Arrastra para moverlo, usa la rueda para cambiar su tamaño o haz clic derecho para elegir otra tecla. **Asignar tecla** espera la siguiente tecla o botón sobre el lienzo. Para definir el centro de cámara crea un círculo provisional y pulsa **Centro de cámara**. El punto dorado muestra dónde comienza el giro. Pulsa **Guardar mapa**.
3. En **Cámara y ratón**, aplica un ajuste al perfil activo. El editor modifica una captura estática, así que vuelve a capturar si giras el teléfono o cambias el diseño del juego.

![Cámara en el entorno de pruebas](camara.png)

| Ajuste inicial | Ratón · 125 Hz | JG · 4 ms |
| --- | --- | --- |
| Sensibilidad horizontal y vertical | 0,26 y 1,01 | 0,079 y 0,128 |
| Activar y pausar | Botón lateral 1 | Ctrl izquierdo |
| Envío solicitado | 125 Hz (8 ms) | 250 Hz (4 ms) |
| DPI y sensibilidad alterna | 800 y 60 % | 800 y 60 % |
| Freno y giro parejo | Desactivados | 6 y activado |

Los ajustes se inspiran en los vídeos. La fórmula de movimiento es propia y la sensación puede variar. Ajusta los DPI según tu ratón. El sondeo nativo sigue el ritmo de envío, sin cambiar la configuración del hardware. Elige una tecla distinta para cada función. Si tu ratón no tiene botón lateral, cámbialo antes de empezar.

4. Activa el mapeador. En Android pulsa **Iniciar pantalla**. En iPhone pulsa **Activar teclas** con un solo receptor abierto. Pon el vídeo en primer plano y pulsa el botón de captura. **Alt izquierdo** aplica sensibilidad alterna. Mantén **Q** en Android o **Ctrl derecho** en el ajuste de iPhone para liberar el cursor temporalmente. Perder el foco cancela la captura. FFplay usa Q y Esc para salir y conserva sus atajos, por lo que conviene evitar esas teclas con LensLink.
5. Pulsa **F8**, gira una vuelta y vuelve a pulsar F8. Registros muestra una estimación de la distancia horizontal en centímetros según los DPI. La aceleración de Windows puede alterar la estimación. El modo Observador cuenta movimientos sin enviar gestos desde el mapeador. El diagnóstico muestra recuentos, sin guardar texto escrito.

En Android, Cámara abre un canal de control de scrcpy 5.1 mediante un puerto ADB local temporal. Al terminar intenta retirar el puerto y el archivo temporal del teléfono. El ratón nativo se desactiva en este modo para evitar entradas duplicadas. Asigna los clics en el editor. **Mantener** requiere Cámara en Android y permite combinar pulsaciones con el giro. Sin Cámara se utiliza el envío de gestos por ADB. En iPhone el movimiento se convierte en deslizamientos separados. WDA puede omitir pulsaciones si ya hay un gesto en curso. No hay joystick analógico ni calibración automática del freno.

El contador opcional de **Vídeo y audio** se coloca abajo a la izquierda. Mide imágenes renderizadas por scrcpy o paquetes de vídeo entregados a FFplay en USB. El segundo dato no mide la frecuencia de la pantalla. El intervalo de envío del ratón tampoco representa la latencia total.

## iPhone en Windows x64

![Pantalla de iPhone en Alex Mobile](iphone.png)

### iOS 27 o posterior por USB sin apps en el teléfono

1. Instala Alex Mobile y [Dispositivos Apple](https://apps.microsoft.com/detail/9np83lwlpz9k) en Windows 10 u 11 de 64 bits. Cierra la ventana antigua de iPhone Link y cualquier otro receptor. Conecta un solo iPhone con un cable de datos y acepta **Confiar** en tu PC.
2. En Ajustes → Privacidad y seguridad activa el **Modo desarrollador**. Reinicia y confirma si iOS lo pide. Mantén el iPhone desbloqueado.
3. En Alex Mobile pulsa **iPhone → Preparar esta PC**. Alex Mobile busca el dispositivo y consulta su modelo y versión cada cuatro segundos en esta página. La detección no certifica que el modo desarrollador esté activo. El motor se extrae del propio EXE y se verifica con SHA-256. No se requiere descargar Visual C++ ni la extensión HEVC de Microsoft Store para este modo.
4. Pulsa **Iniciar transmisión**. El visor en español abre el dispositivo por USB. La primera conexión puede necesitar Internet para preparar la imagen de desarrollo de Apple. Cierra el visor para detener la sesión.
5. Usa el ratón para tocar y arrastrar. Haz clic en **Girar** o pulsa **F6** para dar un cuarto de vuelta. El visor recuerda el giro por separado para las transmisiones verticales y horizontales. **F7** activa o silencia el audio, **F8** alterna entre juego y escritura básica y **F9** vuelve al inicio del iPhone. **F10** recorre 540p, 720p y resolución nativa. El visor inicia en 540p para reducir la carga. El título indica los FPS mostrados y los fotogramas decodificados por segundo. Si ambos son bajos, prueba F12. **Pantalla completa** o **F11** alternan la ventana sin bordes. Puedes salir de ella con **Esc**. Pulsa **F12** durante la transmisión si quieres probar Direct3D 11.
6. **Editor de controles en el visor**. Abre el HUD dentro del juego. Pulsa **Mapear** o **F5** y arrastra **WASD**, **Caminar**, **Cámara**, **Disparo** o **Tecla** desde el panel lateral. Coloca **Caminar** sobre el botón de caminar del juego y pulsa **Mayús** para usarlo. Puedes reasignarlo. Al colocar **Tecla**, admite Mayús, Ctrl, Tab, flechas, símbolos y clic derecho o central además de letras y números. Selecciona una marca para abrir sus propiedades junto a ella. El deslizador **Tamaño** modifica el tamaño de ese control. Haz clic en la **×** de la marca, pulsa **Supr** o usa **Eliminar** para borrarla. Haz doble clic en una marca de teclado para reasignarla. Si eliges una tecla ya asignada a otro toque, una segunda pulsación confirma que quieres moverla o intercambiar ambas asignaciones. Pulsa **Guardar** o **F5** para aplicar el mapa. **Mostrar teclas** o **F1** alternan las marcas y **F4** pausa o activa el mapa.
7. Pulsa **X** para ocultar el cursor y controlar la cámara. Vuelve a pulsar **X** para mostrarlo. Pulsa **Sensibilidad** en la barra del visor. Ajusta Horizontal y Vertical entre 0,01 y 5,00 con los deslizadores o escribe los valores. Pulsa **Guardar** o **F5**. Para cambiar el atajo selecciona la marca de cámara en F5. Los mapas anteriores pasan a usar X, salvo si ya estaba asignada a otra acción, en cuyo caso se conserva esa acción y se usa F2. **Esc** libera el cursor y **Alt** lo muestra temporalmente. Con el cursor visible, el clic izquierdo toca donde apuntas. Con el cursor capturado, los clics usan sus asignaciones. Las teclas mapeadas funcionan en ambos modos. El motor USB envía hasta cinco contactos simultáneos. Coloca **Disparo** sobre el botón de disparar, **Espacio** sobre el salto y **Cámara** en una zona libre. Al pulsar y soltar, el visor filtra hasta dos unidades de movimiento del ratón durante los primeros 22 ms. Si el movimiento supera ese margen, se envía de inmediato. Con **Girar desde disparo**, el ratón arrastra el dedo de Disparo hasta el borde y continúa el giro con otro contacto sin soltar el disparo. Desmarca esa opción para mantener fijo el disparo y mover otro contacto sobre Cámara. **Invertir horizontal** e **Invertir vertical** cambian cada eje por separado. Los dos ejes vienen sin invertir y Girar desde disparo queda activado. Si guardaste la inversión en una versión anterior, desmarca ambas casillas de inversión. Guarda con F5. Las marcas turquesa indican entradas activas del visor. Para aplicar los valores de referencia usa **Sensibilidad → Perfil 0,43 / 0,15 → Guardar**.
   Con el pad WASD en horizontal, el gesto de cámara queda limitado al lado opuesto. Si la marca de cámara está del lado del pad o muy cerca del borde, se usa temporalmente el centro de la zona opuesta sin modificar el mapa guardado. Al alcanzar el borde, el visor continúa el giro con otro arrastre. Al dejar de mover el ratón, el visor termina el gesto tras unos 80–112 ms. El editor limita la vista previa a unos 30 FPS mientras está abierto. WASD mantiene su propio contacto al girar, saltar y disparar. En F5, alinea el punto celeste de WASD con el centro del joystick y guarda con F5. El motor USB envía el centro, el punto medio y el destino en una secuencia y mantiene pulsado hasta soltar.
8. Si prefieres el editor de capturas, elige la orientación y el tamaño definitivos y abre **Mapear teclas → Capturar pantalla**. La captura local incluye todo lo que se vea encima del visor. Define puntos dentro del juego, guarda las teclas y pulsa **Activar teclas**. Repite la captura si giras la imagen, cambias de tamaño o inicias otra sesión. Utiliza un solo mapeador a la vez.

Este modo funciona con el motor USB incluido. El rendimiento depende del hardware, del controlador gráfico, del iPhone y del juego. La validación con un iPhone físico sigue pendiente.

### Si el visor sigue en 0 FPS

La versión 1.5.3 usa WinMM directamente desde AlexMedia.dll y procesa el audio en un hilo independiente. Si falla la salida de sonido, el visor mantiene la imagen y reintenta el audio al recibir datos después de tres segundos. Si aparece **Audio en espera**, comprueba la salida activa de Windows.

El visor muestra la etapa actual y reintenta la conexión inicial hasta tres veces. Si el visor se detiene, anota el código que aparece antes de cerrarlo. No hace falta enviar identificadores del teléfono.

| Código | Qué revisar |
| --- | --- |
| PIPE | Falló la lectura de datos del proceso USB. Anota también el tipo y código de excepción. |
| VIDEO | Anota el paso indicado al pie del aviso. HEVC corresponde a la decodificación y BITMAP a la preparación de la imagen. |
| DEV | El iPhone informó que el modo desarrollador está desactivado. Actívalo, reinicia y confirma. |
| PAIR o LOCK | Desbloquea el iPhone, abre Dispositivos Apple y confirma la confianza en tu PC. |
| USB o LOST | Revisa que Dispositivos Apple siga mostrando un único iPhone conectado por cable. |
| IMAGE o DDI | Comprueba la conexión a Internet para preparar la imagen de desarrollo. |
| BUSY | Cierra Cámara y Notas de Voz o termina la llamada activa. |
| STREAM | Anota también la etapa que aparece a la derecha. El motor no pudo precisar más la causa. |

### USB con audio mediante LensLink (experimental)

![USB con audio](usb.png)

1. Instala Apple Devices o iTunes en Windows x64 y [LensLink Camera](https://apps.apple.com/app/lenslink-camera/id6790673163) en el iPhone. Cierra otros receptores y conecta un solo iPhone por USB. Desbloquéalo y acepta Confiar únicamente en tu propio equipo.
2. En **iPhone → Otras conexiones → USB con audio**, pulsa **Preparar este PC**. Comprueba cuántos teléfonos USB detecta el servicio de Apple. No cambia controladores. Pulsa **Instalar reproductor** para descargar [FFmpeg Essentials 9.1](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) (114 MiB). La aplicación verifica el paquete y FFplay mediante SHA-256.
3. En LensLink elige **Mirror Screen → LensLink Screen → Iniciar transmisión**. Se comparte la pantalla completa, incluidas notificaciones. En el PC elige el audio y pulsa **Iniciar USB**. Para finalizar pulsa **Detener USB** y detén también la emisión en el iPhone.
4. El receptor usa [el protocolo de LensLink](https://github.com/MyNamesEMurray/LensLink/blob/v1.17.1/docs/PROTOCOL.md) por el servicio local de Apple. FFplay reproduce H.264 o HEVC. Windows recibe audio de la app en PCM estéreo de 48 kHz cuando iOS lo permite. El búfer de audio parte de 50 ms. Sube el valor si hay cortes. El audio y el vídeo se reproducen por separado y pueden quedar desfasados.

Este modo es independiente de iMirror y no requiere OBS. La [extensión de pantalla revisada](https://github.com/MyNamesEMurray/LensLink/blob/v1.17.1/ios-app/BroadcastExtension/ScreenStreamPipeline.swift) solicita 30 o 60 FPS. No ofrece 120 FPS por esta vía. Para controles se necesita WDA por separado.

### USB con iMirror

1. Instala [Apple Devices](https://support.apple.com/es-es/118290). Abre Alex Mobile y pulsa **iPhone → Otras conexiones → Instalar iMirror**. Acepta la descarga opcional de 29 MB. Es una versión de prueba externa sin firma. Se verifica el SHA-256 del ZIP antes de extraerlo.
2. Conecta el cable de datos, desbloquea el teléfono y pulsa **Confiar** únicamente si reconoces el ordenador.
3. Pulsa **Iniciar iMirror**. La imagen se abre en su propia ventana. Si la detección automática falla, usa **Settings → Connection → USB**, elige el teléfono y pulsa **Connect**. Confirma que la imagen responde al mover la pantalla. Para la conexión inalámbrica selecciona Wireless y usa Duplicar pantalla desde el centro de control en la misma red.
4. Para el control opcional activa Bluetooth y Control en iMirror. En iPhone activa AssistiveTouch en Ajustes → Accesibilidad → Tocar y empareja el PC desde Dispositivos. Requiere un adaptador compatible. Consulta la [guía del motor](https://github.com/phh235/iphone-mirror-windows/blob/main/docs/USER_GUIDE.md).

Para duplicar por USB con iMirror puedes dejar desactivado el modo desarrollador. Cierra la sesión en iMirror. El sonido queda en el teléfono si la aplicación lo permite. iMirror no reproduce audio en el PC.

### AirPlay con sonido en el PC

1. En **iPhone → Otras conexiones** elige **Instalar AirPlay**. Alex Mobile comprueba el SHA-256 de [UxPlay Windows 2.0.0.1736](https://github.com/leapbtw/uxplay-windows/releases/tag/2.0.0.1736) antes de extraerlo. Es un programa externo sin firma. Puede requerir Bonjour y permiso del firewall para redes privadas.
2. Usa una red privada de confianza. Conecta el PC por Ethernet al mismo router que el iPhone si puedes. Cierra otros receptores. Selecciona **Habilitar audio en el PC** y pulsa **Iniciar AirPlay**. En el iPhone abre Centro de control → Duplicar pantalla → Alex-Mobile. Introduce el PIN mostrado arriba en Alex Mobile.
3. Para cambiar ajustes sal de UxPlay con **Quit** desde la bandeja de Windows. Alex Mobile guarda una copia de la configuración previa en `%APPDATA%\leapbtw\uxplay-windows` y trata de restaurarla al salir si el archivo no ha cambiado.
4. El perfil de 120 FPS solicita 1280 × 720 y un búfer de audio de 20 ms en WASAPI. El búfer inicial es de 50 ms. Si escuchas cortes prueba 50 u 80 ms. Con aceleración automática el motor elige el decodificador disponible. Desactívala para probar decodificación por software. El modo de baja latencia desactiva la sincronización por marcas de tiempo y puede producir desfase entre imagen y sonido.

El iPhone y la aplicación deciden la frecuencia y el contenido que envían. Algunas apps restringen el audio y el vídeo. La opción de 120 FPS es una solicitud al emisor. El contador de scrcpy solo funciona en Android.

### Mapeador WDA para iMirror, UxPlay y LensLink

Necesitas [WebDriverAgent](https://github.com/appium/WebDriverAgent) firmado y en ejecución en tu iPhone, con un túnel local que permita acceder al servicio por `127.0.0.1:8100`. La preparación puede requerir Mac, Xcode, modo desarrollador y firma de Apple. Alex Mobile no instala ni firma WDA. Usa solo un teléfono propio, mantén el puerto privado y cierra el túnel al terminar.

1. Conecta el mismo iPhone a WDA y al motor de vídeo abierto desde Alex Mobile. Comprueba que `http://127.0.0.1:8100/status` responde en tu PC.
2. Pulsa **Mapeador de iPhone → Capturar pantalla**. Comprueba que la captura corresponde al teléfono correcto. Selecciona una posición, una letra, número o Enter y un toque o deslizamiento. Pulsa **Guardar tecla**.
3. Pulsa **Activar teclas** y vuelve a la ventana de iMirror, FFplay o UxPlay. Solo se procesan teclas asignadas en primer plano. Desactívalas antes de cambiar de dispositivo o girar la pantalla y repite la captura después.
4. Se permite un gesto a la vez. Las pulsaciones mientras se procesa el anterior se descartan. WDA no ofrece multitáctil ni control continuo a 500 Hz. Las respuestas de 150 ms o más se indican en Registros. El tiempo registrado mide la petición a WDA, no la latencia visual.

### Cómo medir el retraso

Graba el teléfono y el monitor juntos con otra cámara a 120 o 240 FPS. Cuenta los fotogramas entre el mismo cambio visual en ambas pantallas y multiplica por 1000 dividido entre los FPS de la cámara. A 240 FPS cada fotograma representa unos 4,17 ms. Repite varias veces. Para medir la respuesta completa al teclado incluye la pulsación en la grabación. No se ha medido todavía la latencia con hardware físico.

## Android y baja latencia

En Inicio pulsa **Activar 120 FPS** antes de iniciar la pantalla. El perfil usa H.264, 1280 px de lado máximo, 12 Mbps, pantalla completa y audio con búfer de 20 ms. Conecta por USB para reducir la variación de red. Se configura el búfer de vídeo de scrcpy en 0 ms. La captura, codificación y visualización aún introducen latencia. El encabezado de Alex Mobile muestra los FPS renderizados que comunica scrcpy durante la sesión.

Selecciona una frecuencia de 120 Hz o superior en Windows si tu pantalla la admite. El juego y el móvil también deben admitir la frecuencia elegida. El perfil no cambia los gráficos internos del juego. Puedes elegir hasta 3840 px en Vídeo y audio si el hardware lo permite. Un tamaño mayor puede reducir los FPS.

## Primer inicio en Android

1. Instala **AlexMobile-Setup.exe** en tu cuenta o abre **AlexMobile.exe** directamente. Ambos están sin firma digital. Puedes comparar el resultado de `Get-FileHash .\AlexMobile-Setup.exe` en PowerShell con [SHA256SUMS.txt](SHA256SUMS.txt).
2. Pulsa **Instalar scrcpy + ADB**. Acepta la descarga desde GitHub. Alex Mobile comprueba el SHA-256 del paquete antes de extraerlo. En Ajustes puedes elegir la versión x86 del motor.
3. En el teléfono, habilita las opciones de desarrollador y la depuración USB. Conecta un cable de datos y autoriza solo un PC de confianza. Si el móvil sigue sin aparecer, revisa el controlador USB del fabricante y pulsa **Buscar**.
4. Selecciona el dispositivo y el perfil en Inicio. Pulsa **Iniciar pantalla**. Para cambiar parámetros de vídeo, detén y vuelve a abrir la sesión.

## Wi-Fi en Android 11 o posterior

Con ambos equipos en la misma red de confianza, activa **Depuración inalámbrica**. En el teléfono elige vincular con código. En **Conexión** escribe la IP y el puerto de vinculación junto con el código de seis cifras. Pulsa **Vincular**. Después usa la dirección y el puerto de la pantalla principal de depuración inalámbrica y pulsa **Conectar**. Los dos puertos suelen ser distintos. Desactiva la depuración cuando termines.

## Perfiles y controles

- **Vídeo y audio** permite ajustar el límite de FPS, tamaño máximo, tasa de bits y códec. El rendimiento depende del teléfono. El audio requiere Android 11 o posterior y algunas apps lo bloquean.
- **Controles** permite usar teclado y ratón UHID si son compatibles. En modo normal, el clic toca y el arrastre desliza.
- En **Mapeador**, captura la pantalla, marca un punto, elige una letra o número y guarda el gesto. Activa el mapeador en Mapeador. Vuelve a capturar si giras el teléfono. Solo se procesan teclas asignadas con la ventana de scrcpy en primer plano. En el modo básico cada pulsación produce un toque o deslizamiento discreto. La sensibilidad ajusta la distancia del deslizamiento. No hay joystick continuo. Respeta las reglas de cada juego.
- **Ajustes** incluye tema claro u oscuro, portada local y comprobación manual de versiones publicadas en este repositorio. Al iniciar sin portada local se intenta descargar la imagen del menú desde cdn.imagetourls.com. Si falla se muestra el diseño rojo con la A.
- **Registros** permite revisar los errores. Antes de compartir registros revisa si contienen identificadores o direcciones de red.

El desinstalador conserva el motor, la portada y los perfiles en `%LOCALAPPDATA%\DevAlexzin\AlexMobile`. El motor se descarga de su proyecto original bajo [sus propias licencias](https://github.com/Genymobile/scrcpy/tree/v5.1).

## Compilación y pruebas

En Linux con Bash, Mono (mcs, WinForms, libgdiplus), NSIS 3 y sha256sum, ejecuta desde esta carpeta

```sh
./build.sh
xvfb-run -a ./test.sh
# Para probar también los paquetes de scrcpy, iMirror, UxPlay y FFmpeg
xvfb-run -a ./test.sh /ruta/scrcpy-win32-v5.1.zip /ruta/scrcpy-win64-v5.1.zip /ruta/iMirror-v0.1.0-windows-x64.zip /ruta/uxplay-windows.zip /ruta/ffmpeg-9.1-essentials_build.zip
```

El [directorio native](native/README.md) contiene las fuentes, las licencias y las instrucciones de compilación del motor USB. Las pruebas comprueban argumentos, lectura de dispositivos simulados, perfiles, gestos, rechazo de paquetes alterados y navegación. La captura se tomó con Mono. Quedan pendientes las pruebas nativas de instalación, vídeo, audio y control con Windows y un móvil físico.

Para compilar un instalador destinado a Windows, asigna a `NET48_REFERENCE_ASSEMBLIES` la ruta absoluta al directorio `build/.NETFramework/v4.8` de las referencias oficiales de Microsoft y ejecuta `./build.sh`. Así el compilador usa los contratos de ensamblado de .NET Framework 4.8. [Microsoft.NETFramework.ReferenceAssemblies.net48](https://www.nuget.org/packages/Microsoft.NETFramework.ReferenceAssemblies.net48)
