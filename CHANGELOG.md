# Changelog

## 2026.12.26.00 (2026122600)
- **Seguir y Rumbo, en el mapa**: dos botones pequeños a la izquierda, bajo la barra de grabación.
  En índigo están encendidos y en gris, apagados. El menú lateral sigue teniéndolos y los dos sitios
  dicen siempre lo mismo.
- **Cambiar el nombre de una ruta**: botón del lápiz en cada ruta de la lista. No toca el recorrido ni
  la fecha, no pisa otra ruta con el mismo nombre y avisa si el nombre está vacío. Los botones de cada
  ruta pasan a su propia fila para que el nombre tenga sitio.
- *EN:* Follow and Heading as two small buttons on the map; routes can be renamed from the list.

## 2026.12.13.00 (2026121300)
- **Código DEX reducido con R8** (aviso de Google Play del 2026-12-10: más de 10 MB de DEX sin
  optimizar, plazo 15-2-2027): `AndroidLinkTool=r8` en Release y reglas propias en
  `Platforms/Android/proguard.cfg`. El DEX pasa de 15,2 MB a 8,1 MB. Para ello `AndroidLinkMode`
  pasa de `None` a `SdkOnly` (solo recorta el SDK de .NET, nunca el código de la app): con `None`
  no se generan las reglas que conservan las clases Java enlazadas y R8 quitaba
  `com.microsoft.maui.PlatformInterop` (la app se cerraba al abrirse).
- **Pantalla en horizontal**: fuera el `android:screenOrientation="portrait"` del manifiesto (aviso
  de Play sobre orientación bloqueada en pantallas grandes). La actividad ya declaraba los cambios
  de configuración, así que el mapa no se recarga al girar.
- El paquete lleva también 32 bits (`armeabi-v7a`), para los móviles con Android de 32 bits.
- Probada en un móvil real con Android 16, en vertical y horizontal (permiso de ubicación, mapa con
  posición, importar un GPX, ficha con perfil de desnivel, ruta en el mapa con seguimiento,
  configuración y cambio de idioma): sin cierres.
- Incluye lo que estaba sin publicar desde el 2026-11-25:
- **Corregido: una ruta abierta desde Rutas con el mapa aún cargando no se pintaba.** Si se abría
  una ruta (o «Ver en el mapa» desde su ficha) antes de que el mapa terminara de cargar, por
  ejemplo nada más abrir la app, la ruta se daba por cargada y el mapa se quedaba vacío y sin
  barra de seguimiento. Ahora se espera a que el mapa esté listo, como ya se hacía con el centrado
  inicial. Lo encontró la prueba nueva de la pantalla `Abrir_una_ruta_la_lleva_al_mapa`; lo fija
  `UnaRutaAbiertaAntesDeQueElMapaEsteListoSePintaCuandoLoEsta`.
- **Cobertura de toda la app: 77,8 % → 90,5 %** (constitución General 8.6; solo código ejecutable,
  script común `Mobile/Shared/cobertura-app.py`). El banco crea ahora las pantallas, el menú
  lateral, la App y el arranque de verdad (XAML compilado, sin plataforma debajo) y pulsa sus
  controles: 219 pruebas. Script nuevo `Hiker.Tests/cobertura.ps1`.
- El paso al hilo de la interfaz de lo que llega del GPS y de la brújula (`MauiUiThread`) usa el
  Dispatcher de la pantalla en vez de `MainThread`, con el mismo comportamiento (en el hilo de la
  interfaz, en el acto; desde otro hilo, a su cola); así se puede probar fuera del móvil.
- Fuera código muerto: una sobrecarga de `RouteService.ProcessGpxData` (desde un `MemoryStream`)
  que no se llamaba nunca.
- *EN:* Fixed: a route opened from Routes while the map was still loading was never drawn.
  Whole-app coverage 77.8 % → 90.5 % (219 tests; the pages, Shell, App and startup are now tested).

## 2026.10.25.0 (2026102500)
- **Corregido: tocar fuera del diálogo tiraba la ruta.** Las preguntas «¿Guardar la ruta?» y
  «¿Recuperar la grabación?» se cerraban con un toque fuera, que contaba como «Descartar». Ahora
  solo se cierran con sus botones.
- *EN:* Fixed: tapping outside the "save route" and "recover recording" dialogs discarded the route;
  they now close only with their buttons.

## 2026.10.01.00 (2026100100)
- **Corregido: la hora de los puntos se guardaba sin zona.** El GPX llevaba la hora UTC sin la «Z»
  y al leerla se tomaba por local: en la ficha de una ruta la hora de salida salía dos horas antes
  (en verano en España) y otros programas podían leerla mal. Ahora se guarda en UTC con «Z», y las
  rutas guardadas por versiones anteriores se leen bien. Lo encontraron las pruebas nuevas
  `LaHoraSeGuardaEnUtcYSeLeeIgual` y `LaFichaCalculaYAvisaDeLosCambios`.
- **Corregido: al cerrar el servicio de ubicación no se dejaba de escuchar al GPS** (se marcaba como
  cerrado antes de parar la escucha).
- **Cobertura: la lógica sale de las pantallas** (constitución General 8.6, mínimo 90 % de toda la
  app). Mapa, Rutas, ficha de ruta, menú lateral, Configuración y Acerca de pasan a clases propias
  (`Presenters/`) que se prueban sin móvil; las páginas solo pintan. El GPS, la brújula, las
  preferencias, el servicio en primer plano y los ajustes de batería llegan por interfaz.
  Banco: 176 pruebas; cobertura de toda la app del 37 % al 79 % (con el método nuevo, que cuenta
  las líneas ejecutables de verdad; con el anterior salía un 25 %).
- Fuera código muerto: el servicio de ubicación «de respaldo» (que fingía estar en Madrid), su
  adaptador, un servicio de diálogos sin usar, el guardado de ficheros simulado y la inicialización
  de Windows hecha a mano.
- `appcast.json` anuncia ya esta versión.
- *EN:* Fixed: track point times were saved without a time zone (the route sheet showed the start
  two hours early in Spanish summer time). Fixed: closing the location service did not stop the GPS.
  Screen logic moved out of the pages into tested classes: 176 tests, whole-app coverage 37 % → 79 %.

## 2026.09.30.00 (2026093000)
- **Corregido: el filtro de Kalman del GPS no suavizaba nada.** Recibía la hora en ticks (100 ns)
  cuando cuenta en milisegundos, así que la incertidumbre crecía 10 000 veces más deprisa y cada
  lectura nueva se tomaba casi tal cual. Ahora, con el filtro activo (lo está de fábrica), la traza
  tiembla menos al grabar. Lo encontró la prueba nueva `KalmanSuavizaEntreLecturasSeparadasEnElTiempo`.
- **Corregido: los GPX guardados decían `encoding="utf-16"`** pero se escribían en UTF-8. Dentro de
  Hiker no se notaba, pero otro programa (o leerlo como flujo) podía rechazar el fichero. Ahora
  declaran `utf-8`.
- **Pruebas automáticas** (`Hiker.Tests`, xUnit): GPX, filtros del GPS, grabación y su diario,
  estadísticas de ruta, guardar/listar/borrar rutas, ajuste al mapa, ajustes y traducciones es/en.
- `appcast.json` anuncia ya esta versión.

## 2026.09.28.00 (2026092800)
- **Atribución del mapa**: la licencia ODbL de OpenStreetMap obliga a atribuir y el mapa la tenía
  quitada. Ahora va plegada en un botón «i» arriba a la derecha, debajo del zoom, donde no la tapan
  las barras de grabación, seguimiento ni comparación.
- **Botón de atrás** (constitución Mobile 7): con el menú lateral abierto, lo cierra; con un diálogo
  abierto, lo cierra (salvo «¿Guardar la ruta?» y «¿Recuperar la grabación?», donde un atrás sin
  querer tiraría la caminata); en la ficha de una ruta vuelve a Rutas; en Rutas, Configuración y
  Acerca de vuelve al mapa; y en el mapa oculta la app sin cerrarla. **Nunca para una grabación**.
  En Android 16 el «atrás predictivo» saltaba todo esto y cerraba la app: se desactiva en el
  manifiesto.
- **Gestor global de excepciones** (constitución General 6.12, `Shared/CrashGuard.cs`): un error
  inesperado ya no cierra la app ni corta la grabación; se apunta con su traza en `crash.log` y se
  avisa en el idioma elegido en la app.
- **Corregido: Configuración salía siempre en castellano** con «Español» marcado aunque la app
  estuviera en inglés, y los botones de idioma no hacían nada la primera vez: la pantalla buscaba
  el servicio de traducción antes de tenerlo.
- `appcast.json` anuncia ya esta versión.

## 2026.09.27.00 (2026092700)
- **Toda la interfaz traducida al inglés**: el menú lateral (Mapa, Grabar, Parar, Seguir, Rumbo,
  Guardar, Borrar, Rutas, Configuración, Acerca de) y sus explicaciones, la grabación, el ajuste de
  la ruta al mapa, el seguimiento de una ruta, la recuperación de una grabación interrumpida, los
  diálogos de guardar, importar y eliminar rutas, las tarjetas de la lista (distancia y fecha), la
  pantalla de Configuración, los avisos de batería y segundo plano, el aviso de versión nueva y la
  notificación de «grabando» estaban escritos a mano en castellano. Ahora salen de
  `Translations.csv` (castellano e inglés), y el menú se retraduce al cambiar de idioma.
- **MapLibre GL va dentro de la app**: `maplibre-gl.js`, `maplibre-gl.css` y su licencia
  (BSD-3-Clause) se empaquetan en Resources/Raw en vez de cargarse de unpkg.
- Fuera el mapa de respaldo con Leaflet que había en HomePage: nunca se usaba (map.html va siempre
  en el paquete) y no tenía seguimiento, rumbo ni comparación.
- README y THIRD-PARTY-NOTICES al día: MapLibre GL 4.7.1 con el estilo de OpenFreeMap en lugar de
  Leaflet y las teselas de OpenStreetMap; permisos reales del manifiesto.
- `appcast.json` anuncia la última versión publicada (2026.09.19.02) en vez de la 2026.07.20.0.

## 2026.09.19.02 (2026091902)
- **Configuración simplificada**: fuera la configuración del GPS (GPS nativo, intervalo, precisión) y
  los botones Guardar y Restablecer. Solo queda el idioma, que se guarda solo al pulsarlo.

## 2026.09.19.01 (2026091901)
- **Ficha de ruta** desde el botón de información de la lista: distancia, desnivel positivo y
  negativo (suavizados para no sumar el ruido del GPS), altitud máxima, mínima y diferencia,
  duración, tiempo en movimiento, ritmo, velocidad media y máxima, número de puntos, fecha y el
  **perfil de desnivel** dibujado (altitud según la distancia). Desde ahí, «Ver en el mapa».

## 2026.09.19.00 (2026091900)
- **Corregido: el mapa se quedaba en Madrid aunque la cabecera ya enseñara la posición real.** El
  centrado inicial se lanzaba «a los dos segundos» de cargar el mapa, y con un WebView lento la
  función del mapa aún no existía: la llamada se perdía en silencio. Ahora se pregunta al WebView
  si el mapa está listo (hasta 15 s) y, si la posición llegó antes, se centra en cuanto lo está.
  Además, mover el mapa y pintar el punto de posición ya no esperan a que cargue el estilo (sin
  red o con red lenta se ve la posición igual).

## 2026.08.29.1 (202608291)
- **Corregido: la grabacion perdia puntos con la pantalla apagada o la app en segundo plano.** Eran
  tres fallos a la vez y se han arreglado los tres:
  - Quien escuchaba al GPS era la pagina del mapa, a traves de MAUI Essentials y con precision
    «media». Con la pantalla apagada la pagina deja de recibir y los proveedores que no son GPS los
    suspende el sistema en reposo. **Ahora escucha el propio servicio en primer plano**, pidiendo el
    proveedor GPS (con la red como apoyo), que es lo que Android sigue entregando mientras corre un
    servicio de tipo `location`.
  - Los puntos solo existian en memoria hasta que el usuario pulsaba «guardar»: si Android mataba el
    proceso en una ruta larga, se perdia todo. **Ahora cada punto se escribe en un diario en disco
    nada mas llegar**, y al volver a abrir la aplicacion se ofrece recuperar la grabacion
    interrumpida.
  - Con el servicio recreandose solo (Sticky), la grabacion no se reanudaba porque el estado vivia
    en la pagina. **La grabacion es ahora un servicio de aplicacion** (`TrackRecorder`) y el servicio
    la reanuda desde el diario al recrearse.
- Se coge un **bloqueo parcial de CPU** (`WAKE_LOCK`) mientras dura la grabacion: sin el, con la
  pantalla apagada el procesador se duerme entre posicion y posicion y la traza sale a rachas. Se
  suelta al parar de grabar.

## 2026.08.28.1 (202608281)
- **Grabacion de la ruta con seguimiento en vivo** (nota de autor del 2026-08-01). La logica ya
  estaba en el code-behind, pero se habia quedado sin ningun control en pantalla al pasar el mapa
  a pantalla completa: no habia forma de grabar. Ahora hay un boton de grabar en el mapa y, al
  pulsarlo, una barra con el tiempo, la distancia y los puntos que se llevan, con el trazado
  dibujandose sobre el mapa. Al parar se ofrece guardar la ruta como GPX o descartarla.
- **Servicio en primer plano de tipo `location`** mientras se graba: sin el, Android deja de
  entregar posiciones a los pocos minutos de apagar la pantalla y la ruta sale a trozos. Lleva
  notificacion permanente, que es el requisito de Android y ademas deja claro que se esta
  grabando. Se aniaden `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_LOCATION` y `POST_NOTIFICATIONS`
  al manifiesto; **no** hace falta `ACCESS_BACKGROUND_LOCATION`, que es de alta revision en Play.
- **API objetivo 36** (`net9.0-android36.0` + `TargetSdkVersion` explicito): requisito de Google
  Play para cualquier actualizacion desde el 31-ago-2026. Antes resolvia a 35.
- Correccion: los controles de grabacion llevan `ZIndex` explicito. Sin el, el WebView del mapa se
  quedaba con el toque y el boton no llegaba a pulsarse (comprobado en dispositivo).

## 2026.07.20.0 (202607200)
- Conformidad con la constitucion: tipografia del sistema (sin fuentes propias embebidas),
  colores/tamaños a tokens semanticos, botones de idioma con estilo, retirada la dependencia
  Microsoft.Maui.Controls.Compatibility.
- GPS: corregido que la geolocalizacion no arrancaba (servicios a Singleton); primer fix por
  red/fused para tablets wifi; sitúa correctamente.
- Mapa MapLibre GL + OpenFreeMap; menu hamburguesa con submenu de acciones desplegable; barra de
  estado en la cabecera y mapa a pantalla completa.
- Comprobacion de version al arrancar (constitucion seccion 15).

## 2026-06-26 - Cumplimiento de la constitucion (mejora tecnica, sin publicacion)
- Incorporada la constitucion canonica como submodulo Git en `constitution/` (repo donki/constitution).
- Completada `constitucion.md`: `Helpers/` y plataformas secundarias en la estructura; minimo privilegio con `maxSdkVersion`; gobernanza de logs; nueva seccion 14 (internacionalizacion) y 15 (documentos de gobernanza y submodulos).
- Minimo privilegio en AndroidManifest: `READ_EXTERNAL_STORAGE` acotado a `maxSdkVersion=32` y `WRITE_EXTERNAL_STORAGE` a `maxSdkVersion=28` (Android moderno no los solicita).
- README: documentado el submodulo de la constitucion y actualizada la nota de permisos de almacenamiento.
- Pendiente de validacion manual: export GPX en dispositivo Android API ≤ 28 (cambio de manifest).

## 2026-05-20 - Hiker 1.9.326 (1)
- Alineacion de scripts de build/publicacion con la constitucion del proyecto.
- Endurecimiento de manejo de secretos en scripts PowerShell.
- Validaciones de publicacion para pista internal y control de metadata/version.
