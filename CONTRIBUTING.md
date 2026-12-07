# Cómo contribuir a πDF

Gracias por el interés. πDF pretende ser un editor de PDF libre, completo y sin
funciones bloqueadas; cualquier ayuda que mantenga ese rumbo es bienvenida.

## Antes de empezar

- Abre un *issue* para cambios grandes antes de escribir código.
- Para errores, incluye la versión de Windows, la de πDF y, si puedes, el PDF que
  falla (o uno mínimo que reproduzca el problema).
- No envíes documentos con datos personales.

## Preparar el entorno

```powershell
pwsh build/new-dev-cert.ps1     # certificado de firma para desarrollo
pwsh build/trust-dev-cert.ps1   # confiarlo en el equipo (pide administrador)
pwsh build/fetch-pdfium.ps1     # binarios de PDFium
pwsh build/build.ps1            # compila y firma
pwsh build/build.ps1 -Run -Document C:\ruta\documento.pdf
pwsh build/test.ps1             # compila, firma y ejecuta las pruebas
```

Requisitos: Windows 10 22H2 o superior y .NET SDK 10.

### Por qué hay que firmar

Windows 11 con Smart App Control activo bloquea los binarios sin reputación que no
tienen firma válida **y una cadena de confianza aceptada por la política del
equipo**, incluidos los que acabas de compilar. Por eso:

1. `new-dev-cert.ps1` crea el certificado en tu almacén de usuario.
2. `trust-dev-cert.ps1` instala la clave pública en los almacenes de la máquina
   (es el paso que requiere administrador).
3. `build.ps1` firma la salida con ese certificado.

No se desactiva Smart App Control en ningún momento. En un equipo sin Smart App
Control puedes usar `-SkipSign`.

## Estilo de código

- El repositorio compila con **advertencias como errores** y analizadores de .NET
  activados; una contribución no puede añadir advertencias.
- El código, los nombres y los comentarios van en **español** (la interfaz también).
- Comentarios solo cuando aporten contexto que el código no da.
- Nada de dependencias nuevas sin justificar la licencia: **solo MIT, BSD, Apache-2.0
  o MPL-2.0**, y nunca con topes de ingresos o uso.

## Pruebas

- Toda corrección de un error debe traer una prueba que falle sin el cambio.
- Para cambios en el motor de render o en la escritura de PDF, añade además un
  caso al corpus de interoperabilidad (el archivo debe abrirse en Acrobat, Edge y
  pasar `qpdf --check`).

## Commits

- Mensajes en imperativo y en español: `Añade selección de texto en el visor`.
- Un commit por cambio lógico.
- Firma tus commits con `git commit -s` (Developer Certificate of Origin).

## Licencia de las contribuciones

Al enviar una contribución aceptas que se distribuya bajo **GPL-3.0-or-later**. El proyecto y
su marca pertenecen a **Tech Solutions LLC**, que es su autora y titular.
