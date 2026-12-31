<a href="https://www.buymeacoffee.com/thibaut_watrisse" target="_blank"><img src="https://cdn.buymeacoffee.com/buttons/default-orange.png" alt="Buy Me A Coffee" height="41" width="174"></a>

# CopyAndSimulateKeyboard

**[Français](#français) · [English](#english)**

## Français

Tape au clavier le contenu du presse-papiers, dans les VM (Proxmox VE…), consoles et bureaux à distance où le copier-coller ne fonctionne pas.

### Utilisation

1. Lancez `CopyAndSimulateKeyboard.exe` (Windows 10 1903+ ou 11, rien à installer). Une icône apparaît près de l'horloge.
2. Choisissez le clavier **de la machine cible** : clic droit sur l'icône.
3. Copiez du texte, cliquez dans la machine cible, pressez **Ctrl+Maj+V**.

**Échap** arrête la frappe. Changer de fenêtre l'arrête aussi.

Vous ne connaissez pas la disposition de la cible ? Menu **Détecter la disposition de la cible** : l'outil tape quatre caractères et vous indiquez ce qui s'affiche.

### Réglages

| Réglage | Rôle |
|---|---|
| Raccourci | `Ctrl+Maj+V` par défaut ; `Ctrl+Alt+V` prend le relais s'il est déjà pris. Tant que l'outil est actif, le raccourci ne parvient plus aux autres programmes : utilisez **Pause** au besoin. |
| Clavier de la cible | Belge, français (cible Windows ou Linux), américain, britannique |
| Mode d'envoi | **Touches physiques** pour les VM, consoles et RDP. **Caractères** pour les applications Windows ordinaires : tout Unicode, sans tenir compte de la disposition. |
| Vitesse | Passez à **Lente** si des caractères manquent |
| Confirmation | Demandée si le texte contient des retours à la ligne, dépasse 500 caractères ou contient des caractères impossibles à taper |
| Par application | Disposition, mode et vitesse propres à un programme, par exemple `mstsc.exe` |

### En cas de problème

- **Mauvais caractères** : la disposition choisie n'est pas celle de la cible. Relancez la détection. Dans Proxmox, laissez l'option *Keyboard Layout* de la VM sur *Default*.
- **Caractères manquants** : choisissez la vitesse Lente.
- **Touche Ctrl ou Maj bloquée dans la cible** : menu **Débloquer le clavier de la cible**.
- **Rien ne s'écrit dans une fenêtre administrateur** : lancez aussi l'outil en administrateur.
- **Avertissement SmartScreen ou antivirus** : l'exe n'est pas signé. Vous pouvez le compiler vous-même.

### Confidentialité

Le presse-papiers est lu uniquement quand vous pressez le raccourci. Il n'est ni modifié, ni affiché, ni enregistré, ni envoyé sur le réseau. Les réglages sont dans `%APPDATA%\CopyAndSimulateKeyboard\settings.ini`.

### Depuis la version 1

Fermez `Paste-QWERTY.exe` et `Paste-AZERTY-BE.exe` s'ils tournent encore : cette application les remplace tous les deux, ainsi que `StopDaemons.bat`.

## English

Types the clipboard on the keyboard, into VMs (Proxmox VE…), consoles and remote desktops where copy-paste does not work.

### Usage

1. Run `CopyAndSimulateKeyboard.exe` (Windows 10 1903+ or 11, nothing to install). An icon appears near the clock.
2. Choose the **target machine's** keyboard: right-click the icon.
3. Copy some text, click into the target machine, press **Ctrl+Shift+V**.

**Esc** stops typing. So does switching to another window.

Not sure about the target's layout? Use **Detect the target's layout**: the tool types four characters and you pick what is displayed.

### Settings

| Setting | Purpose |
|---|---|
| Hotkey | `Ctrl+Shift+V` by default; `Ctrl+Alt+V` takes over if it is already in use. While the tool is active, other programs no longer receive the hotkey: use **Pause** if needed. |
| Target keyboard | Belgian, French (Windows or Linux target), US, UK |
| Sending mode | **Physical keys** for VMs, consoles and RDP. **Characters** for ordinary Windows applications: all of Unicode, whatever the layout. |
| Speed | Choose **Slow** if characters are missing |
| Confirmation | Asked if the text contains line breaks, exceeds 500 characters or contains characters that cannot be typed |
| Per application | Layout, mode and speed for one program, for example `mstsc.exe` |

### Troubleshooting

- **Wrong characters**: the chosen layout is not the target's. Run the detection again. In Proxmox, leave the VM's *Keyboard Layout* option on *Default*.
- **Missing characters**: choose the Slow speed.
- **Ctrl or Shift stuck in the target**: use **Unlock the target's keyboard**.
- **Nothing is typed into an administrator window**: run the tool as administrator too.
- **SmartScreen or antivirus warning**: the exe is not signed. You can build it yourself.

### Privacy

The clipboard is read only when you press the hotkey. It is never modified, displayed, stored or sent over the network. Settings are in `%APPDATA%\CopyAndSimulateKeyboard\settings.ini`.

### Coming from version 1

Close `Paste-QWERTY.exe` and `Paste-AZERTY-BE.exe` if they are still running: this application replaces both, and `StopDaemons.bat`.

## Compilation / Build

[.NET SDK 8+](https://dotnet.microsoft.com/download), Windows ou/or Linux :

```
dotnet test tests/Tests.csproj
dotnet build src/App/CopyAndSimulateKeyboard.csproj -c Release -o dist
```
