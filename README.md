# DiscordBee (fork con portadas de imgbb)

Plugin de MusicBee que muestra en tu perfil de Discord la canción que estás escuchando.
Este fork, para Windows, parte de [doujincafe/doujincafe-discordbee](https://github.com/doujincafe/doujincafe-discordbee),
que a su vez es un fork de [sll552/DiscordBee](https://github.com/sll552/DiscordBee).

*English: MusicBee → Discord Rich Presence plugin. This fork shows the activity as "Listening to", puts the song title on the
main line, uploads album covers to imgbb, and fixes several connection bugs. See "Cambios" below.*

## Novedades en 1.6.0

- **Botones configurables (hasta 2).** Por defecto se activa **"View album on Last.fm"**, que abre la página del álbum
  (`https://www.last.fm/music/[AlbumArtist]/[Album]`). El segundo botón, que viene desactivado, abre la canción en Last.fm.
  Puedes cambiar el texto y la URL de cada uno, y usar cualquier campo entre corchetes: los valores se codifican para URL
  (los espacios pasan a `+`).
  Discord muestra los botones **solo a los demás**: en tu propio perfil no los ves.
- **Opción para mostrar u ocultar el icono de reproducir/pausa**, el círculo pequeño en la esquina de la portada
  (*Show play / pause icon*).
- **Año junto al álbum:** la tercera línea muestra `Álbum (2007)`. Si la canción no tiene año, el paréntesis vacío desaparece.

## Cambios en 1.5.0

**El nombre de la canción ya va donde debe**
- Antes Discord mostraba "Jugando a **MusicBee**", con `Artista - Álbum` en la línea principal y el título abajo.
- Ahora la actividad es de tipo **Escuchando** y queda así:
  - Línea 1 (negrita): **título de la canción** (`[TrackTitle]`)
  - Línea 2: artista (`[Artist]`)
  - Línea 3 (texto de la imagen grande): álbum (`[Album]`)
- En la lista de miembros y en el estado corto se lee "Escuchando **Título de la canción**" en lugar de "Escuchando MusicBee".
  Puedes cambiarlo en *Status in member list shows*.
- Con el tipo "Escuchando" Discord muestra una **barra de progreso** (como Spotify).

**Portadas del álbum con imgbb**
- Sube la portada de la canción que suena a [imgbb](https://imgbb.com) y la usa como imagen grande en Discord.
- Cada portada se sube **una sola vez**: el enlace se guarda en una caché (`imgbb-cache.json`), así que las demás canciones del mismo álbum no vuelven a subirla.
- Las portadas grandes se reducen a 512×512 en JPEG antes de subirse, para que la subida sea rápida.
- Mientras sube la portada (o si falla) se muestra la imagen por defecto (`logo`).
- La ventana de ajustes muestra el último error (por ejemplo, una API key incorrecta).

**Otras mejoras y arreglos**
- Cambiar el *Client ID* se aplica al guardar; ya no hace falta reiniciar MusicBee.
  Antes el cliente se cerraba y nunca se volvía a crear.
- Si Discord no estaba abierto, antes se creaba un cliente nuevo en cada intento de conexión fallido y se iban acumulando
  (fuga de hilos y conexiones). Ahora la librería reintenta sola.
- Al adelantar o retroceder la canción, el tiempo y la barra de progreso se corrigen en unos 3 segundos (MusicBee no avisa de esos saltos).
- Los cambios de etiquetas de la canción actual y las portadas que se descargan tarde actualizan el estado al momento.
- Los títulos muy largos se recortan con "…" en vez de fallar. Discord admite como máximo 128 caracteres.
- Un archivo de ajustes dañado ya no impide que cargue el plugin.
- "Restore Defaults" ya no falla cuando hay más archivos en la carpeta del plugin.
- Los metadatos se leen una sola vez en cada actualización, en vez de unas 8.
- Todas las actualizaciones están protegidas para que un error nunca afecte a MusicBee.
- Se actualizó DiscordRichPresence de 1.0.175 a 1.6.1 y Newtonsoft.Json a 13.0.3.
- El proyecto pasó al formato SDK moderno: compila con `dotnet build` y sin Visual Studio.

## Instalación

1. Cierra MusicBee.
2. Descomprime `DiscordBee-1.6.0.zip` (en la sección *Releases* de GitHub) y copia los 3 archivos (`mb_DiscordBee.dll`, `DiscordRPC.dll`, `Newtonsoft.Json.dll`)
   en la carpeta de plugins de MusicBee, normalmente `C:\Program Files (x86)\MusicBee\Plugins`.
   Si tenías una versión anterior, reemplaza los archivos. Windows pedirá permiso de administrador.
3. Abre MusicBee. Si no aparece activo, ve a *Edit → Preferences → Plugins* y activa **DiscordBee**.
4. En Discord: *Ajustes de usuario → Privacidad de actividad →* activa "Compartir tu actividad".

> **Versión Microsoft Store de MusicBee:** usa el botón "Add Plugin" en *Preferences → Plugins* y selecciona el `.zip`.

## Configurar imgbb (portadas)

1. Entra en <https://api.imgbb.com/>, inicia sesión (es gratis) y pulsa **Get API key**.
2. En MusicBee: *Edit → Preferences → Plugins → DiscordBee → Configure*.
3. En **Album cover (imgbb)** marca *Upload album cover to imgbb*, pega tu API key y pulsa **Save and Close**.

Notas:
- Las imágenes subidas a imgbb son públicas para quien tenga el enlace, y quedan en tu cuenta de imgbb.
- La API key se guarda en texto plano en los ajustes del plugin, en tu carpeta de datos de MusicBee.
- **Clear cache** borra la lista de portadas ya subidas. Después se vuelven a subir cuando suenen. Las imágenes que ya están en imgbb no se borran.
- Discord tarda unos segundos en mostrar una imagen externa nueva.

## Personalizar

En la ventana de ajustes puedes escribir cualquier campo de MusicBee entre corchetes, por ejemplo `[TrackTitle]`, `[Artist]`,
`[Album]`, `[Year]` o `[Genre]`. El botón **Placeholders** muestra todos los campos con los valores de la canción actual.

| Campo | Dónde aparece en Discord | Por defecto |
|---|---|---|
| Details (caja superior) | Línea 1, en negrita | `[TrackTitle]` |
| State (caja inferior) | Línea 2 | `[Artist]` |
| Large Image Text (caja de la imagen) | Línea 3 / al pasar el ratón por la portada | `[Album] ([YearOnly])` |
| Small Image Text | Al pasar el ratón por el icono ▶ / ⏸ (si está activado) | `[Volume]%` |
| `( [TrackNo] of [TrackCount] )` | "(3 de 12)" | número de pista |
| Button 1 / Button 2 | Botones bajo la actividad (los ven los demás) | Álbum en Last.fm / canción en Last.fm (desactivado) |

Los paréntesis `()` que quedan vacíos porque falta un dato se quitan solos. Si quieres el año original y no el de la
edición, usa `[OriginalYear]`.

Ejemplos de URL para botones:
- Álbum en Last.fm: `https://www.last.fm/music/[AlbumArtist]/[Album]`
- Canción en Last.fm: `https://www.last.fm/music/[Artist]/_/[TrackTitle]`
- Buscar en YouTube: `https://www.youtube.com/results?search_query=[Artist]+[TrackTitle]`

Si ya habías guardado textos personalizados con la versión anterior, se mantienen. Para recuperar los nuevos valores pulsa
**Restore Defaults** y luego **Save and Close**.

### ¿Por qué el encabezado sigue diciendo "MusicBee"?

"Escuchando **MusicBee**", en la tarjeta del perfil, es el **nombre de la aplicación de Discord** que usa el plugin. Discord no deja cambiarlo
desde el plugin. Si quieres otro nombre (por ejemplo "Música"):
1. Crea una aplicación en <https://discord.com/developers/applications> con ese nombre.
2. Copia su *Application ID* en el campo **Client ID** del plugin.
3. Si quieres los iconos ▶/⏸/⏹ y el logo, súbelos en *Rich Presence → Art Assets* con los nombres `logo`, `play`, `pause` y `stop`.
   Hay iconos de ejemplo en la carpeta `Icons/`.

## Compilar

Necesitas el [.NET SDK](https://dotnet.microsoft.com/download) 6 o superior. No hace falta Visual Studio.

```powershell
dotnet build DiscordBee.csproj -c Release
```

Los archivos quedan en `bin\Release\`. Para copiarlos directamente a MusicBee, desde una terminal de administrador:

```powershell
dotnet build DiscordBee.csproj -c Release -p:MusicBeePluginsDir="C:\Program Files (x86)\MusicBee\Plugins"
```

También se puede abrir `DiscordBee.sln` con Visual Studio 2022.

## Librerías y recursos

- [Discord RPC C#](https://github.com/Lachee/discord-rpc-csharp) (MIT)
- [Newtonsoft.Json](https://www.newtonsoft.com/json) (MIT)
- [imgbb API](https://api.imgbb.com/)
- [Logo de MusicBee](https://ru.wikipedia.org/wiki/%D0%A4%D0%B0%D0%B9%D0%BB:MusicBee_Logo.png)

Código original: [sll552/DiscordBee](https://github.com/sll552/DiscordBee). Licencia: ver `LICENSE`.
