# ErgoQuest VR

Serious game in **realtà virtuale** che insegna a regolare la postazione al computer per una postura corretta. Funziona sia su **PC** (mouse e tastiera) sia con il visore **Meta Quest 3**.

Sviluppato per la tesi di laurea triennale in Informatica all'Università degli Studi di Bari «Aldo Moro» (2026), all'interno del progetto di ricerca **SAFETi**, in collaborazione con il Politecnico di Bari.

## Come si gioca

- Si sceglie il personaggio, **Mirko** o **Sabina**: due persone di altezza diversa.
- Ogni persona parte da una postazione regolata male, scelta a caso a ogni partita.
- Il giocatore regola **sedia, scrivania, tastiera, mouse, monitor e poggiapiedi** mentre il manichino svolge tre attività: **lettura, digitazione e uso del mouse**.
- Il gioco valuta la postura e dà un **suggerimento** per ogni voce da correggere.
- **Ergo Vision**: la scena si scurisce e sulle articolazioni del manichino compaiono pallini colorati con l'angolo misurato (verde = OK, giallo = attenzione, rosso = critico).
- **Confronto prima/dopo**: la postazione di partenza e quella sistemata vengono mostrate affiancate.
- Ci sono anche un tutorial iniziale, un'opzione per nascondere i colori della valutazione e la registrazione dei dati della sessione in un file CSV.

## Aspetti tecnici

- **Manichino animato con cinematica inversa**: si adatta alle regolazioni della postazione, con mani, piedi e sguardo.
- **Calcolo degli angoli articolari** e valutazione rispetto a intervalli di riferimento e regole sulla postazione.
- **Un unico progetto per PC e visore**: all'avvio il gioco riconosce se il Quest 3 è collegato (Meta Horizon Link, con cavo o Air Link) e sceglie la modalità.
- 27 script C#, circa 7.200 righe di codice, in `Assets/_Project`.

## Tecnologie

Unity 6.3 LTS · Universal Render Pipeline · C# · OpenXR · XR Interaction Toolkit · Input System · Meta Quest 3

## Struttura

| Percorso | Contenuto |
| --- | --- |
| `Assets/_Project/Scripts/` | Logica del gioco: flusso, valutazione, angoli, regolazioni, Ergo Vision, confronto |
| `Assets/_Project/Scenes/Main.unity` | Scena principale |
| `Assets/_Project/Config/` | Profili dei personaggi |
| `Assets/_Project/Models/`, `Grafica/` | Manichino, animazioni, arredi e materiali |

## Come aprirlo

1. Installa **Unity 6000.3.27f1** (6.3 LTS) da Unity Hub.
2. In Unity Hub: **Add › Add project from disk** e scegli la cartella del repository. Alla prima apertura Unity ricostruisce i file temporanei: ci vuole qualche minuto.
3. Apri la scena `Assets/_Project/Scenes/Main.unity` e premi **Play**.
4. Senza visore il gioco parte in modalità PC. Con il Quest 3 collegato tramite Meta Horizon Link parte in modalità visore.

## Crediti

- Modelli 3D, texture e cielo: [Poly Haven](https://polyhaven.com) e [ambientCG](https://ambientcg.com), con licenza CC0.
- Manichino Y Bot e animazioni: [Mixamo](https://www.mixamo.com) (Adobe).
- Esempi dello XR Interaction Toolkit di Unity.
- Le regole ergonomiche e gli intervalli di riferimento si basano sui materiali del team SAFETi.
