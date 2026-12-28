using UnityEngine;

// Dati di un personaggio (Mirko, Sabina...). Si crea dal menu:
// clic destro nella cartella > Create > ErgoQuest > Profilo personaggio.
[CreateAssetMenu(fileName = "NuovoProfilo", menuName = "ErgoQuest/Profilo personaggio")]
public class CharacterProfile : ScriptableObject
{
    public string displayName = "Mirko";

    [Tooltip("Statura in centimetri")]
    public float heightCm = 176f;

    [Tooltip("Colore per distinguere i personaggi")]
    public Color bodyColor = Color.white;
}
