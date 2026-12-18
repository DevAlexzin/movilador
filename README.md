# Alex Mobile · DevAlexzin

Versión 1.5.16 para Windows. En iPhone con iOS 27 o posterior, abre **iPhone → Preparar esta PC** y pulsa **Iniciar transmisión**. El visor USB incluye vídeo HEVC, audio AAC-ELD, un editor de controles sobre el juego (**F5**) y pantalla completa sin bordes (**F11**). En Android puedes usar scrcpy con el editor visual y los ajustes de cámara.

**[Descargar instalador de Windows](https://github.com/DevAlexzin/movilador/raw/refs/heads/main/AlexMobile/AlexMobile-Setup.exe)** · [Ejecutable portátil](https://github.com/DevAlexzin/movilador/raw/refs/heads/main/AlexMobile/AlexMobile.exe) · [Guía y pruebas](AlexMobile/README.md) · [SHA-256](AlexMobile/SHA256SUMS.txt)

Versión de prueba sin firma digital. Necesitas Internet para preparar el motor y Dispositivos Apple para iPhone. El visor abre la transmisión por CPU. Cuando ya se vea la imagen, **F12** permite probar Direct3D 11. El visor comienza con un límite de 1280 × 720 en horizontal o 720 × 1280 en vertical. **F10** recorre los perfiles de 540p, 720p y tamaño nativo. El ajuste reduce el trabajo de dibujo en el PC. Los FPS dependen del equipo y del juego.

![Inicio de Alex Mobile en el entorno de pruebas](AlexMobile/preview.png)

---

## Catálogo anterior de versiones de LyXel

**Desarrollado por [DevAlexzin](https://github.com/DevAlexzin)** · [Repositorio Movilador](https://github.com/DevAlexzin/movilador)

| Sistema | Lanzador portátil |
| --- | --- |
| Windows 10 y 11 de 64 bits | [Descargar Movilador-amd64.exe](https://github.com/DevAlexzin/movilador/raw/refs/heads/main/Movilador-amd64.exe) |
| Windows 10 de 32 bits | [Descargar Movilador-386.exe](https://github.com/DevAlexzin/movilador/raw/refs/heads/main/Movilador-386.exe) |

## Uso

1. Descarga el archivo para tu equipo. Los ejecutables están sin firma digital. Para revisar la integridad, compara el resultado de `Get-FileHash .\Movilador-amd64.exe -Algorithm SHA256` en PowerShell con [SHA256SUMS.txt](SHA256SUMS.txt). Cambia el nombre del archivo si usas la edición de 32 bits.
2. Abre el EXE. El catálogo se guarda en la caché local de Windows bajo `DevAlexzin\Movilador` y se abre en el navegador predeterminado. Puedes cerrar la pestaña para salir. También puedes abrir [index.html](index.html) como archivo local sin ejecutar el lanzador.
3. Selecciona Windows o Linux. Busca por número, nombre o canal. El encabezado muestra la versión estable más reciente del catálogo para el sistema elegido.
4. Pulsa **Notas** para revisar la compatibilidad y **EXE**, **ZIP** o **TAR.GZ** para descargar el archivo oficial. Cuando el editor lo proporciona, **SHA-256** abre el archivo de comprobación de esa versión.
5. **Actualizar catálogo** consulta GitHub para incorporar publicaciones recientes durante la sesión. El catálogo incluido funciona sin conexión. Las descargas requieren Internet. La portada solicita la imagen de portada a cdn.imagetourls.com y muestra el monograma M si no se puede cargar.

El catálogo inicial incluye 39 versiones de Windows y 4 de Linux, incluidas versiones antiguas con el nombre MobiladorSteX. Las versiones de prueba pueden ser inestables.

Este lanzador independiente facilita el acceso a las publicaciones de [sudoNks/Lyxel](https://github.com/sudoNks/Lyxel/releases). LyXel pertenece a su autor original, sudoNks. Para controlar el teléfono se necesita instalar LyXel por separado. El lanzador no incluye ni ejecuta sus instaladores automáticamente.

## Compilación

Desde esta carpeta, con Go 1.22 o posterior, un intérprete de shell y sha256sum, ejecuta `./build.sh`. Se usó Go 1.27.5 para los binarios incluidos. Para actualizar los datos incorporados antes de compilar, ejecuta `node catalog.mjs` con Node.js 24 y acceso a la API pública de GitHub. Los dos archivos EXE incorporan el catálogo HTML completo. No se requiere Node.js ni Go para usarlos.
