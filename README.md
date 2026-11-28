# NomaiVR Lying Down

Mod independiente de Outer Wilds para ajustar el pitch de NomaiVR jugando tumbado con Meta Quest por PCVR. Compilado con NomaiVR 2.10.0 y OWML 2.16.3.

## Controles

- **Ajustar**. Apoya ambos pulgares en las superficies capacitivas de descanso de los mandos Touch. Mantén el contacto e inclina el mando izquierdo hacia arriba o abajo. Al retirar cualquiera de los pulgares, el ángulo queda fijo. Puedes repetir el gesto hasta llegar a ±180°.
- **Restablecer**. Mantén el pulgar izquierdo en su superficie y da dos toques rápidos con el derecho, con el mando izquierdo quieto. La vista vuelve suavemente a 0°.

Las superficies de descanso (`thumbrest`) son las zonas capacitivas junto a los botones, separadas de los joysticks. El grip izquierdo activa el agarre y el modo de alabeo, y el gatillo izquierdo controla el empuje hacia abajo y la pinza. El mod añade dos acciones de contacto libres en el binding de Quest y conserva las asignaciones de exploración, nave y herramientas. [Binding original de Oculus Touch](https://github.com/Raicuparta/nomai-vr/blob/master/Unity/Assets/StreamingAssets/SteamVR/oculus_touch.json)

El pitch se aplica a un padre común de la cámara y de las manos. El pivote se captura en la cabeza al empezar el ajuste desde 0° y se vuelve a capturar al reconstruir el rig. Así se conserva el tracking 6DOF y el ángulo persiste entre escenas y reinicios del bucle durante la partida.

## Instalación

1. Instala OWML y NomaiVR con Outer Wilds Mod Manager.
2. Extrae la carpeta `LyingDown.NomaiVR` de `dist/LyingDown.NomaiVR.zip` en `%APPDATA%\OuterWildsModManager\OWML\Mods`.
3. Conecta el Quest a SteamVR y arranca el juego desde el Mod Manager. Usa el binding predeterminado de Oculus Touch. El gesto requiere que el enlace PCVR exponga el sensor `thumbrest` de cada mando a SteamVR.

Si usas un binding personalizado, puedes añadir en SteamVR las acciones **Lying Down: Left Thumb Rest** y **Lying Down: Right Thumb Rest** como contactos de los dos reposapulgares. El mod genera sus archivos adicionales de SteamVR en su propia carpeta.

## Compilación

Con el SDK de .NET, el Developer Pack de .NET Framework 4.8 y NomaiVR instalado, ejecuta lo siguiente en PowerShell.

```powershell
dotnet build .\NomaiVRLyingDown.csproj -c Release
```

El resultado se guarda en `bin/Release/net48`. Para instalar una compilación propia, copia `NomaiVRLyingDown.dll`, `manifest.json` y `default-config.json` en `OWML/Mods/LyingDown.NomaiVR`.

Si las rutas difieren de las del Mod Manager, puedes indicar `-p:OwmlDir=…`, `-p:NomaiVrDir=…` y `-p:GameManagedDir=…`. `GameManagedDir` apunta a `OuterWilds_Data/Managed` del juego.
