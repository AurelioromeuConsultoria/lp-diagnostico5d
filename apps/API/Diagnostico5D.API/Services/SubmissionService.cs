using Diagnostico5D.API.Data;
using Diagnostico5D.API.DTOs;
using Diagnostico5D.API.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Diagnostico5D.API.Services;

public class SubmissionService(
    AppDbContext db,
    IEvolutionApiService evolutionApi,
    IDevolutivaPdfService pdfService,
    ILogger<SubmissionService> logger,
    IConfiguration configuration) : ISubmissionService
{
    public async Task<IEnumerable<SubmissionDto>> GetAllAsync()
    {
        var submissions = await db.Submissions
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync();

        return submissions.Select(ToDto);
    }

    public async Task<SubmissionDto?> GetByIdAsync(int id)
    {
        var submission = await db.Submissions.FindAsync(id);
        return submission is null ? null : ToDto(submission);
    }

    public async Task<LookupResponse> LookupByWhatsappAsync(string whatsapp)
    {
        var digits = Regex.Replace(whatsapp, @"\D", "");

        var submissions = await db.Submissions
            .Where(s => s.Status == "parcial")
            .OrderByDescending(s => s.UpdatedAt)
            .ToListAsync();

        var match = submissions.FirstOrDefault(s =>
            Regex.Replace(s.Whatsapp ?? "", @"\D", "") == digits);

        if (match is null)
            return new LookupResponse(false, null);

        return new LookupResponse(true, ToDto(match));
    }

    public async Task<CreateResponse> CreateAsync(CreateSubmissionRequest req)
    {
        var submission = new Submission
        {
            Nome        = req.Nome.Trim(),
            Whatsapp    = req.Whatsapp?.Trim(),
            Status      = req.Status,
            UltimoBloco = req.UltimoBloco,
            Fase        = "em_preenchimento",
            CreatedAt   = DateTime.Now,
            UpdatedAt   = DateTime.Now,
            Q1 = req.Q1,  Q2 = req.Q2,  Q3 = req.Q3,  Q4 = req.Q4,  Q5 = req.Q5,
            Q6 = req.Q6,  Q7 = req.Q7,  Q8 = req.Q8,  Q9 = req.Q9,  Q10 = req.Q10,
            Q11 = req.Q11,Q12 = req.Q12,Q13 = req.Q13,Q14 = req.Q14,Q15 = req.Q15,
            Q16 = req.Q16,Q17 = req.Q17,Q18 = req.Q18,Q19 = req.Q19,Q20 = req.Q20,
            Q21 = req.Q21,Q22 = req.Q22,Q23 = req.Q23,Q24 = req.Q24,Q25 = req.Q25,
        };

        db.Submissions.Add(submission);
        await db.SaveChangesAsync();
        return new CreateResponse(true, submission.Id);
    }

    public async Task<bool> UpdateAsync(int id, UpdateSubmissionRequest req)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        var eraParicial = submission.Status == "parcial";

        submission.Nome        = req.Nome.Trim();
        submission.Whatsapp    = req.Whatsapp?.Trim();
        submission.Status      = req.Status;
        submission.UltimoBloco = req.UltimoBloco;
        submission.UpdatedAt   = DateTime.Now;
        submission.Q1 = req.Q1;  submission.Q2 = req.Q2;  submission.Q3 = req.Q3;
        submission.Q4 = req.Q4;  submission.Q5 = req.Q5;  submission.Q6 = req.Q6;
        submission.Q7 = req.Q7;  submission.Q8 = req.Q8;  submission.Q9 = req.Q9;
        submission.Q10 = req.Q10;submission.Q11 = req.Q11;submission.Q12 = req.Q12;
        submission.Q13 = req.Q13;submission.Q14 = req.Q14;submission.Q15 = req.Q15;
        submission.Q16 = req.Q16;submission.Q17 = req.Q17;submission.Q18 = req.Q18;
        submission.Q19 = req.Q19;submission.Q20 = req.Q20;submission.Q21 = req.Q21;
        submission.Q22 = req.Q22;submission.Q23 = req.Q23;submission.Q24 = req.Q24;
        submission.Q25 = req.Q25;

        // Transições automáticas de fase
        if (req.UltimoBloco > 0 &&
            submission.Fase is "novo" or "convite_enviado" or null)
            submission.Fase = "em_preenchimento";

        if (req.Status == "completo" && eraParicial)
        {
            submission.ConcluidoEm = DateTime.Now;
            submission.Fase = "aguardando_analise";
        }

        await db.SaveChangesAsync();

        // Envia WhatsApp de confirmação quando finaliza
        if (req.Status == "completo" && eraParicial && !string.IsNullOrWhiteSpace(submission.Whatsapp))
        {
            var resultado = await EnviarMensagemConfirmacaoAsync(submission);
            if (resultado.Sucesso)
            {
                submission.WhatsappEnviado   = true;
                submission.WhatsappEnviadoEm = DateTime.Now;
                await db.SaveChangesAsync();
            }
        }

        return true;
    }

    public async Task<bool> UpdateBloco6Async(int id, Bloco6Request req)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        submission.B6GovFinanceiroStatus   = req.B6GovFinanceiroStatus;
        submission.B6GovFinanceiroQuebra   = req.B6GovFinanceiroQuebra;
        submission.B6IdentidadeAutoStatus  = req.B6IdentidadeAutoStatus;
        submission.B6IdentidadeAutoQuebra  = req.B6IdentidadeAutoQuebra;
        submission.B6GovInteriorStatus     = req.B6GovInteriorStatus;
        submission.B6GovInteriorQuebra     = req.B6GovInteriorQuebra;
        submission.B6AmbienteStatus        = req.B6AmbienteStatus;
        submission.B6AmbienteQuebra        = req.B6AmbienteQuebra;
        submission.B6EspiritualidadeStatus = req.B6EspiritualidadeStatus;
        submission.B6EspiritualidadeQuebra = req.B6EspiritualidadeQuebra;
        submission.B6SinteseGeral          = req.B6SinteseGeral;
        submission.UpdatedAt               = DateTime.Now;

        // Transição automática: bloco6 preenchido → diagnosticado
        if (!string.IsNullOrWhiteSpace(req.B6SinteseGeral) && submission.Fase != "concluido")
            submission.Fase = "diagnosticado";

        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        db.Submissions.Remove(submission);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> EditarCadastroAsync(int id, EditarCadastroRequest req)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        submission.Nome      = req.Nome.Trim();
        submission.Whatsapp  = req.Whatsapp?.Trim();
        submission.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateMentorAsync(int id, MentorRequest req)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        submission.MentorRevisado   = req.Revisado;
        submission.MentorObservacao = req.Observacao;
        submission.UpdatedAt        = DateTime.Now;

        // Transição automática: revisado → concluido / desmarcado → diagnosticado
        if (req.Revisado)
            submission.Fase = "concluido";
        else if (submission.Fase == "concluido")
            submission.Fase = "diagnosticado";

        await db.SaveChangesAsync();
        return true;
    }

    public async Task<EvolutionApiResult> ReenviarWhatsappAsync(int id)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null)
            return new EvolutionApiResult { Sucesso = false, MensagemErro = "Não encontrado.", StatusCode = 404 };

        if (string.IsNullOrWhiteSpace(submission.Whatsapp))
            return new EvolutionApiResult { Sucesso = false, MensagemErro = "Sem número de WhatsApp.", StatusCode = 400 };

        var resultado = await EnviarMensagemConfirmacaoAsync(submission);

        if (resultado.Sucesso)
        {
            submission.WhatsappEnviado   = true;
            submission.WhatsappEnviadoEm = DateTime.Now;
            submission.UpdatedAt         = DateTime.Now;
            await db.SaveChangesAsync();
        }

        return resultado;
    }

    public async Task<bool> UpdateFaseAsync(int id, string fase)
    {
        var submission = await db.Submissions.FindAsync(id);
        if (submission is null) return false;

        submission.Fase      = fase;
        submission.UpdatedAt = DateTime.Now;

        // Sincroniza mentorRevisado com fase concluido
        if (fase == "concluido")
            submission.MentorRevisado = true;
        else if (submission.MentorRevisado && fase != "concluido")
            submission.MentorRevisado = false;

        await db.SaveChangesAsync();
        return true;
    }

    public async Task<CreateResponse> CriarConvidadoAsync(CriarConvidadoRequest req)
    {
        var submission = new Submission
        {
            Nome        = req.Nome.Trim(),
            Whatsapp    = req.Whatsapp?.Trim(),
            Status      = "parcial",
            UltimoBloco = 0,
            Fase        = "novo",
            CreatedAt   = DateTime.Now,
            UpdatedAt   = DateTime.Now,
        };

        db.Submissions.Add(submission);
        await db.SaveChangesAsync();

        // Envia WhatsApp com o link do formulário
        if (!string.IsNullOrWhiteSpace(submission.Whatsapp))
        {
            var appUrl = configuration["AppUrl"]?.TrimEnd('/') ?? "https://diagnostico5d.com.br";
            var link   = $"{appUrl}/diagnostico.html?wpp={Uri.EscapeDataString(submission.Whatsapp)}";
            var primeiroNome = submission.Nome.Split(' ')[0];

            var mensagem =
                $"Olá, {primeiroNome}! 🙌\n\n" +
                $"Seu *Diagnóstico 5D* está disponível para ser preenchido.\n\n" +
                $"Preencha com muita atenção!\n\n" +
                $"Acesse o link abaixo e responda as perguntas no seu tempo:\n" +
                $"{link}\n\n" +
                $"Qualquer dúvida, estamos aqui. 😊";

            var resultado = await evolutionApi.EnviarMensagemTextoAsync(submission.Whatsapp, mensagem);

            if (resultado.Sucesso)
            {
                submission.Fase            = "convite_enviado";
                submission.WhatsappEnviado = true;
                submission.WhatsappEnviadoEm = DateTime.Now;
                await db.SaveChangesAsync();
            }
            else
            {
                logger.LogWarning("Falha ao enviar convite para {Whatsapp}: {Erro}", submission.Whatsapp, resultado.MensagemErro);
            }
        }

        return new CreateResponse(true, submission.Id);
    }

    // ── Devolutiva PDF ────────────────────────────────────────────────────────

    public async Task<(string? PdfPath, string? Error)> GerarPdfAsync(int id)
    {
        var s = await db.Submissions.FindAsync(id);
        if (s is null) return (null, "Submission não encontrada");

        var path = await pdfService.GerarAsync(s);
        s.DevolutivaPdfPath = path;
        await db.SaveChangesAsync();
        return (path, null);
    }

    public async Task<EvolutionApiResult> EnviarDevolutivaAsync(int id)
    {
        var s = await db.Submissions.FindAsync(id);
        if (s is null)
            return new EvolutionApiResult { Sucesso = false, MensagemErro = "Submission não encontrada", StatusCode = 404 };

        if (string.IsNullOrWhiteSpace(s.Whatsapp))
            return new EvolutionApiResult { Sucesso = false, MensagemErro = "Número de WhatsApp não cadastrado", StatusCode = 400 };

        // Sempre gera de novo para enviar o texto mais recente do Bloco 6,
        // mesmo que um PDF antigo já tenha sido salvo.
        s.DevolutivaPdfPath = await pdfService.GerarAsync(s);
        await db.SaveChangesAsync();

        var primeiroNome = s.Nome.Split(' ')[0];
        var caption =
            $"{primeiroNome}, seu Diagnóstico 5D está aqui. 🎯\n\n" +
            "Cada resposta que você deu foi analisada com cuidado — e o que está nesse relatório foi preparado especialmente para você.\n\n" +
            "Leia com calma, sem pressa. Às vezes o que mais transforma não é o que a gente espera encontrar.\n\n" +
            "Qualquer dúvida ou insight que surgir, pode trazer. Estou aqui.\n\n" +
            "— Sandro Lopez";

        var nomeArquivo = $"Devolutiva-{string.Concat(s.Nome.Split(' ').Take(2))}.pdf";

        return await evolutionApi.EnviarDocumentoAsync(s.Whatsapp, s.DevolutivaPdfPath, nomeArquivo, caption);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<EvolutionApiResult> EnviarMensagemConfirmacaoAsync(Submission submission)
    {
        var primeiroNome = submission.Nome.Split(' ')[0];
        var mensagem =
            $"Olá, {primeiroNome}! 🙌\n\n" +
            $"Recebemos seu *Diagnóstico 5D* completo!\n\n" +
            $"Em breve a equipe do Ap. Sandro Lopez vai analisar suas respostas e entrar em contato com você com o diagnóstico personalizado.\n\n" +
            $"Fique atento ao WhatsApp. 😊";

        var resultado = await evolutionApi.EnviarMensagemTextoAsync(submission.Whatsapp!, mensagem);

        if (!resultado.Sucesso)
            logger.LogWarning("Falha ao enviar WhatsApp para {Whatsapp}: {Erro}", submission.Whatsapp, resultado.MensagemErro);

        return resultado;
    }

    private static SubmissionDto ToDto(Submission s) => new(
        s.Id, s.Nome, s.Whatsapp, s.Status, s.UltimoBloco, s.CreatedAt, s.UpdatedAt, s.ConcluidoEm,
        s.Q1,  s.Q2,  s.Q3,  s.Q4,  s.Q5,
        s.Q6,  s.Q7,  s.Q8,  s.Q9,  s.Q10,
        s.Q11, s.Q12, s.Q13, s.Q14, s.Q15,
        s.Q16, s.Q17, s.Q18, s.Q19, s.Q20,
        s.Q21, s.Q22, s.Q23, s.Q24, s.Q25,
        s.B6GovFinanceiroStatus,   s.B6GovFinanceiroQuebra,
        s.B6IdentidadeAutoStatus,  s.B6IdentidadeAutoQuebra,
        s.B6GovInteriorStatus,     s.B6GovInteriorQuebra,
        s.B6AmbienteStatus,        s.B6AmbienteQuebra,
        s.B6EspiritualidadeStatus, s.B6EspiritualidadeQuebra,
        s.B6SinteseGeral,
        s.WhatsappEnviado, s.WhatsappEnviadoEm,
        s.MentorRevisado, s.MentorObservacao,
        s.Fase ?? "novo",
        s.DevolutivaPdfPath
    );
}
