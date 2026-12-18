# Motor USB x64 de Alex Mobile 1.5

El visor de WinForms usa dos componentes incluidos como recursos en AlexMobile.exe y extraídos en el perfil de Windows al preparar el equipo. También se comprueban sus hashes antes de abrirlos. Se pueden reemplazar al recompilar el programa con otras versiones de los componentes.

* **AlexUSB.exe** es un proceso de consola con la biblioteca de [iPhone Link 5.1.0](https://github.com/kelvindaniyar/iphone-link/releases/tag/v5.1.0). El archivo de fuentes contiene el subdirectorio rust-v4/crates del proyecto. La compilación de este cliente utiliza dependencias locales. El script bridge.py adapta la salida para pasar paquetes al visor y limita la reconexión al dispositivo USB inicial. El programa no incluye la interfaz de iPhone Link, LocalSend ni la sincronización de portapapeles.
* **AlexMedia.dll** usa [FFmpeg n8.1.2](https://github.com/FFmpeg/FFmpeg/tree/n8.1.2) sin modificaciones y codec.c. Decodifica HEVC mediante Direct3D 11 cuando está disponible y usa la CPU como alternativa. La imagen se convierte a BGRA a la resolución de salida del visor. Decodifica AAC-ELD de 48 kHz a PCM estéreo de 16 bits y lo reproduce con waveOut. Para probar la salida de audio en check.exe, define ALEX_TEST_AUDIO=1.
* El transporte usa tuberías de proceso. Cada paquete empieza por un byte de tipo (1 vídeo Annex B, 2 audio) y cuatro bytes de longitud en orden de menor a mayor peso. Si la cola se llena, se pide un cuadro clave. El visor usa la última imagen disponible. La entrada solo admite comandos definidos de toque, teclas, inicio, renovación de imagen y cierre.
* Consulta [los avisos y licencias](AVISOS.txt). Las fuentes suministradas están en [source](source).

## Recompilar

En Linux x64 instala Rust estable con el destino x86_64-pc-windows-gnu, MinGW-w64 GCC con los comandos x86_64-w64-mingw32-gcc y binutils en PATH, NASM, Make, Python 3, Bash, tar y coreutils. Se usaron Rust 1.100.1, GCC MinGW 14 y NASM 2.16.03. Desde AlexMobile ejecuta los siguientes comandos. Para reemplazar solo una biblioteca, compila el componente y ejecuta el último comando para incrustarlo.

```sh
bash native/build.sh
bash build.sh
```

## Comprobar la DLL de Windows

Las muestras sintéticas incluidas son un cuadro rojo de 640 × 360 y una unidad de audio AAC-ELD estéreo de 480 muestras por canal. Desde native, con MinGW y Wine de 64 bits, ejecuta

```sh
x86_64-w64-mingw32-gcc check.c AlexMedia.dll -o check.exe
wine64 check.exe red.hevc test.eld
```

La prueba comprueba el color y el reescalado en modo CPU y automático, informa qué decodificador se usó y verifica los 1920 bytes de PCM. También puede ejecutarse directamente en Windows.
El visor envía instantáneas de hasta cinco contactos. contacts.rs codifica los informes 0x09 del servicio 257. Referencia de protocolo https://github.com/doronz88/pymobiledevice3/blob/master/pymobiledevice3/remote/core_device/hid_service.py
