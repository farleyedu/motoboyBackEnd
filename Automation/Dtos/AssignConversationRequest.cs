// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
namespace APIBack.Automation.Dtos
{
    public class AssignConversationRequest
    {
        public int IdAgente { get; set; }
        public string? NomeAgente { get; set; }
        /// <summary>Passar para alguem da equipe que ainda nao tem registro de agente.</summary>
        public int? IdUsuario { get; set; }
        /// <summary>Assumir mesmo estando com outra pessoa (quem tem assumir_conversa pode).</summary>
        public bool Forcar { get; set; }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================

