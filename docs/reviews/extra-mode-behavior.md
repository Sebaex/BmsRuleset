# Revisión de Extra Mode

## Alcance y referencias

- El baseline local, `origin/dev` en el fork y `upstream/dev` en Sebaex coincidían en `743e9cc923516aaf01687aa6f26e6542c9eaa0a2`. Se creó `fix/extra-mode-behavioral-parity` desde ese punto. La carpeta inicial era una copia de archivos sin `.git` y difería del baseline. El trabajo se hizo en un clon separado. [Baseline](https://github.com/Sebaex/BmsRuleset/commit/743e9cc923516aaf01687aa6f26e6542c9eaa0a2)
- La implementación de Sebaex corresponde a **Extra Mode**. El nombre y el commit inicial ya lo identifican. La correspondencia con `MakeExtraChart` incluye los umbrales 1.000/1.200, el carril más frecuente de cada sample, la herencia desde el slot anterior, los intervalos de 60.000/45.000/30.000 divididos por BPM y la alternancia en 10K y 14K. El código del proyecto OpenLR2 expone además `ADD NOTES` como opción independiente con probabilidad mediante `m_addnote`. Esta evidencia identifica el comportamiento implementado, aunque no establece qué fuente consultó el autor. [Sebaex](https://github.com/Sebaex/BmsRuleset/commit/2d36f0b8ef3bd3f196e90357cd73d5728de76f83) · [OpenLR2, reconstrucción de beta3](https://github.com/gomazk/OpenLR2/blob/583a38503555e59c4bafa49d60b9d0714c9007c2/LR2f.cpp#L24799) · [Opciones en el cargador](https://github.com/gomazk/OpenLR2/blob/583a38503555e59c4bafa49d60b9d0714c9007c2/LR2f.cpp#L26736)
- Se contrastó esa reconstrucción con OpenLR2 `a6efe2d789158baf9e1ffd669d5e8b6547a3b5e9`. Se ejecutó como referencia diferencial el `ExtraNoteModifier` de Endless Dream `9103bb10553b02d70ac04206d912dc7483a8eea3` con su jbms-parser `52c5ddcb6bf96a2688c36fee30586c89bfe49f99`. La compilación de BmsRuleset usó osu!lazer `169c0208248cf562a7c75a7a431e51c0e3dac0a1`. [OpenLR2 actual inspeccionado](https://github.com/gomazk/OpenLR2/blob/a6efe2d789158baf9e1ffd669d5e8b6547a3b5e9/LR2/LR2_bmsload.cpp#L1198) · [Modificador Java](https://github.com/seraxis/lr2oraja-endlessdream/blob/9103bb10553b02d70ac04206d912dc7483a8eea3/core/src/bms/player/beatoraja/pattern/ExtraNoteModifier.java) · [jbms-parser](https://github.com/seraxis/jbms-parser/tree/52c5ddcb6bf96a2688c36fee30586c89bfe49f99)

## P0 · Defectos reproducidos y cambios

| Hallazgo | Baseline observado | Resultado esperado y verificado |
|---|---|---|
| H1 · Minas | En `occupancy.bms`, promocionar BGM eliminaba la mina original. Un caso aislado también colocó un tap en el mismo carril y tiempo de una mina. | Se conserva la mina y se rechaza el destino que coincide con su tiempo. La mina sigue fuera del conteo de densidad y de las preferencias por sample. |
| H2 · LN | El inicio ya bloqueaba por coincidencia temporal. El cuerpo y la cola admitían taps, incluso cuando un LN anterior se extendía más allá de otro objeto. | El inicio, el cuerpo y la cola se reservan de forma inclusiva. El tiempo inmediatamente posterior vuelve a ser elegible si satisface la separación existente. |
| H3 · Destino DP | La quinta tecla de 10K, séptima de 14K y novena de 18K se descartaban incluso estando libres. En 18K un desplazamiento cruzó de un lado al otro. En un layout saturado se omitía la tecla homóloga libre. | El límite de la búsqueda usa teclas por lado. Los desplazamientos suceden dentro de cada lado y la tecla homóloga se considera al agotar la búsqueda. Los casos ejercitan las dos mitades de 18K, la alternancia 10K/14K y el scratch de ambos lados. |

El único archivo productivo es `BmsExtraChartProcessor.cs` (+73/−49 líneas). La lista de salida conserva las referencias a todos los objetos originales. El índice de ocupación por carril registra minas como instantes y LN como intervalos, con el mayor extremo acumulado para resolver intervalos solapados. Se consulta por búsqueda binaria junto al índice de inicios ya existente. En DP se conserva la prioridad por distancia y paridad y se respeta el orden de lados original cuando sus candidatos son válidos. El BGM se retira por índice únicamente al emitir un tap con el mismo tick, tiempo, sample y volumen.

## P1 y P2 · Generación y discrepancias

| Comportamiento | Evidencia y decisión |
|---|---|
| Asociación, aliases y elegibilidad | `generation.bms` coloca el slot `01` habitual en su carril preferente y `02`, alias de `01`, en el carril remapeado. El `03` exclusivo de BGM permanece en BGM. Java promociona los tres y busca a partir de sus promociones anteriores, comparando el índice WAV. La asociación de Sebaex coincide en su enfoque con `MakeExtraChart`. |
| Separación, BPM y densidad | A 750 ms, el segundo `01` va al carril 4 en Auto y al 3 en Level2. A 3.000 ms ambos niveles vuelven a elegir el 3 tras el cambio de BPM. Java repite el carril 1 a 500 y 750 ms. `depth` limita iteraciones en el mismo timeline. Auto y los niveles cambian separación entre notas en el ruleset. Se conservan los parámetros de Extra Mode. |
| Scratch, búsqueda y corte | Con scratch activo, Java reutiliza el carril 0 en varios instantes del fixture de ocupación. El ruleset sigue su orden de búsqueda por distancia. En el acorde saturado, ambos promocionan al scratch si está habilitado y conservan el evento BGM si está excluido. Java también promociona el evento a 6.000 ms, que el ruleset conserva tras la última nota jugable. |
| H5 · Simultáneos en Java | A 3.000 ms, `depth=1` deja `01` en el carril 3 y `02` en BGM. Con `depth=2`, `02` queda en el mismo carril y `01` desaparece de ambos destinos. `blank` se calcula antes del bucle y `TimeLine.setNote()` sustituye la nota. El ruleset verifica ocupación después de cada promoción y conserva ambas ocurrencias cuando los dos BGM son elegibles, incluidos duplicados idénticos. |

En la primera ronda, el diff de generación se limitó a las correcciones estructurales de P0. Quedaron abiertas las reglas de scratch en DP, los umbrales con LN, la precisión de los intervalos, el último timeline y la herencia de alias al cambiar de dígito. La reconstrucción consultada también contiene el límite DP por módulo. La corrección DP aplica el layout y la ocupación del ruleset como contrato. La ejecución Java es una prueba del modificador y su parser, mediante un adaptador de la superclase que descarta el indicador de asistencia. Las trazas diferenciales normalizan `(Tick, Time, Lane, SampleKey, NoteType, Duration)` y las filas BGM de los dos fixtures 5K. Java se probó a nivel de algoritmo, y la validación de audio en C# cubre los eventos y sus volúmenes.

## Validación

Los mismos 27 casos filtrados de Extra Mode dieron **10 correctos y 17 fallidos** en el baseline y **27 correctos** en el candidato. Las verificaciones incluyen determinismo, conservación de originales y de la multiplicidad de BGM, destino válido, ausencia de colisiones nuevas, conversiones posteriores y composición con No Mine. Pasaron también las **241 regresiones filtradas** de decodificación, conversión, consultas de timing, No Mine, Invert y Lane Random. Release compiló con SDK .NET 10.0.401. La compilación del candidato mostró dos advertencias de nulabilidad en archivos ajenos al cambio.

La tabla mide la mediana de siete aplicaciones de Extra Mode por chart después de una aplicación de calentamiento, fuera de decodificación y conversión. Los tiempos son una muestra acotada en una máquina, con distinta cantidad de promociones entre versiones.

| Chart real | Originales | BGM iniciales | Promociones baseline → candidato | Mediana baseline → candidato |
|---|---:|---:|---:|---:|
| `03_outlaw_spa.bms` | 1.666 | 2.833 | 979 → 905 | 6,792 → 5,022 ms |
| `_14ANOTHER.bms` | 1.689 | 1.895 | 1.004 → 1.005 | 8,511 → 4,662 ms |
| `7HYPER.bml` | 972 | 1.843 | 132 → 132 | 5,194 → 4,846 ms |

Para regenerar las trazas Java en Windows, usa los checkouts fijados arriba en `$endlessDream` y `$jbmsParser`, desde la raíz del ruleset. Los nombres de archivo siguen `fixture-depth-scratch.csv`.

```powershell
$fixtures = 'osu.Game.Rulesets.BmsRuleset.Tests/reference_fixtures/extra-mode'
$classes = Join-Path $env:TEMP 'bms-extra-mode-reference'
New-Item -ItemType Directory -Path $classes -Force | Out-Null
$parserSources = (Get-ChildItem "$jbmsParser/src" -Filter '*.java' -Recurse).FullName
$modifier = "$endlessDream/core/src/bms/player/beatoraja/pattern/ExtraNoteModifier.java"
javac -encoding UTF-8 -cp "$jbmsParser/lib/*" -d $classes @parserSources $modifier "$fixtures/ExtraModeReference.java"
java -cp "$classes;$jbmsParser/lib/*" bms.player.beatoraja.pattern.ExtraModeReference "$fixtures/occupancy.bms" 2 false
```

## Segunda ronda · H6 a H8

El punto de partida fue `a7d2b0f4e945f944f36a57e83360cbb927a98c39`, común a la rama local y publicada. El `dev` del fork y el de Sebaex coincidían en `743e9cc923516aaf01687aa6f26e6542c9eaa0a2`. [Baseline de la segunda ronda](https://github.com/hinobara-ctrl/BmsRuleset/commit/a7d2b0f4e945f944f36a57e83360cbb927a98c39)

**H6 confirmado.** El parser empaqueta los dígitos en campos de seis bits. Por eso `10` vale 64 y restarle uno produce 63, fuera de ambos alfabetos. En base 36, el predecesor es `0Z` (35). En base 62 es `0z` (61). La rama activa del BMS seleccionaba correctamente la base durante el parseo, pero el resultado de la conversión perdía ese dato. Ambos fixtures mantuvieron `10` y `11` como BGM en el baseline. El commit `d4b41939` propaga el indicador interno de base y usa el predecesor real al cruzar el límite. Ambos fixtures pasan a promocionar `10` y `11` a los carriles 3 y 5, con los mismos ticks, tiempos, samples y volúmenes. Los controles conservan BGM cuando falta el slot intermedio, el alias apunta a un recurso no elegible o `0Z` aparece en base 62. La prueba selecciona `#BASE 62` durante la materialización de una rama y reconvierte el beatmap antes de aplicar Extra Mode. Se conservan la codificación, la elegibilidad por recurso y el remapeo de carriles.

**H7 refutado como defecto.** OpenLR2 convierte la cabeza del LN en un evento jugable antes de llamar a `MakeExtraChart`. La cola de canal LN queda fuera del rango contado y el marcador `LNOBJ` se mueve a ese mismo rango de canales de cola. En el ruleset, la unidad de densidad es el objeto jugable. El gauge puede contar dos juicios para CN/HCN, con un propósito distinto. Pasaron en ambas versiones los siete casos que distinguen las separaciones iniciales de Auto en 999, 1.000, 1.199 y 1.200, Level1 en 999 y 1.000 y Level2 en 999, con taps, un LN y una mina. El conteo de densidad sigue usando un objeto por LN y excluye minas. La evidencia histórica procede de las dos fuentes reconstruidas de OpenLR2. [Conversión de canales LN](https://github.com/gomazk/OpenLR2/blob/583a38503555e59c4bafa49d60b9d0714c9007c2/LR2f.cpp#L26559) · [Conteo de `MakeExtraChart`](https://github.com/gomazk/OpenLR2/blob/583a38503555e59c4bafa49d60b9d0714c9007c2/LR2f.cpp#L24799)

**H8 confirmado.** Con una última nota normal, el BGM del límite se promociona y el posterior se conserva. Con un LN que termina a 5.250 ms, el baseline descarta BGM que aún cae dentro del gameplay, también cuando un tap a 4.000 ms empieza después de la cabeza. El candidato compara el tiempo del BGM con el mayor final jugable en milisegundos. Esto conserva el tiempo y tick proyectados por el parser, también con BPM y STOP dentro del LN. Un fixture a BPM 147 separa el tiempo del BGM y `StartTime + Duration` por una unidad de redondeo del tipo `double`. El corte y el índice de ocupación comparten el mismo margen de una unidad representable para el final de un LN con duración positiva, de modo que ese BGM se promociona a otro carril y el del siguiente tick permanece en BGM. La validación cubre la igualdad con el límite y la exclusión de una mina posterior del horizonte jugable.

### Validación de la segunda ronda

Los 42 casos filtrados de Extra Mode, incluidos los 27 de la primera ronda, pasaron de **37/42** en el baseline a **42/42**. Los cinco fallos iniciales fueron dos cadenas de alias y tres casos de final de LN. En la prueba intermedia, comparar directamente con `GetEndTime()` corrigió los dos cortes ordinarios y dejó fallando el caso fraccional. Pasaron **241/241** regresiones de la primera ronda. Release compiló con las mismas dos advertencias de nulabilidad ajenas a Extra Mode.

| Cambio | Líneas productivas añadidas | Eliminadas | Neto |
|---|---:|---:|---:|
| H6 · Base y predecesor de alias | 14 | 2 | +12 |
| H8 · Corte y ocupación al final jugable | 8 | 3 | +5 |
| **Total** | **22** | **5** | **+17** |

Los tres charts reales conservaron los mismos objetos, promociones y BGM. Sus trazas normalizadas tuvieron el mismo SHA-256 en el baseline, después de H6 y después de H8. Las aserciones verificaron por separado la conservación de los eventos de audio con su volumen y multiplicidad, la ausencia de colisiones, los carriles, el determinismo y las conversiones posteriores. Los tiempos siguientes son medianas de siete aplicaciones por chart tras una de calentamiento. Miden Extra Mode, con la decodificación y conversión fuera de la medición. La variación entre corridas limita las conclusiones de rendimiento.

| Chart real | Promociones en ambas versiones | Mediana baseline → candidato |
|---|---:|---:|
| `03_outlaw_spa.bms` | 905 | 5,470 → 5,008 ms |
| `_14ANOTHER.bms` | 1.005 | 6,191 → 6,075 ms |
| `7HYPER.bml` | 132 | 7,112 → 5,138 ms |

La densidad y los niveles manuales, la elegibilidad por recurso, el remapeo, el orden de búsqueda de carriles y la protección de minas conservan sus reglas. La comparación histórica se limita a la reconstrucción de OpenLR2. La comparación de rendimiento se limita a los tres charts de la primera ronda.
