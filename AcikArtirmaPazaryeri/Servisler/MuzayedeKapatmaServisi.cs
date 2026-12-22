using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Hubs;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Servisler
{
    // Arka planda sürekli çalışır: süresi dolan Aktif müzayedeleri bulur ve kapatır.
    // En yüksek teklif rezervi karşılıyorsa (ya da rezerv yoksa) Satildi olur ve kazanan yazılır,
    // hiç teklif yoksa ya da rezerv karşılanmadıysa Satilmadi olur.
    public class MuzayedeKapatmaServisi : BackgroundService
    {
        private static readonly TimeSpan KontrolAraligi = TimeSpan.FromSeconds(15);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<MuzayedeHub> _hub;
        private readonly ILogger<MuzayedeKapatmaServisi> _logger;

        public MuzayedeKapatmaServisi(IServiceScopeFactory scopeFactory, IHubContext<MuzayedeHub> hub, ILogger<MuzayedeKapatmaServisi> logger)
        {
            _scopeFactory = scopeFactory;
            _hub = hub;
            _logger = logger;
        }

        // Rezerv yoksa ya da en yüksek teklif rezerve ulaştıysa true.
        public static bool RezervKarsilandi(Muzayede muzayede)
        {
            if (muzayede.GuncelFiyat == null)
            {
                return false;
            }
            return muzayede.RezervFiyati == null || muzayede.GuncelFiyat >= muzayede.RezervFiyati;
        }

        // Kapanış kararı: en yüksek teklifi veren kazanır, yoksa satılmadı.
        public static (MuzayedeDurumu Durum, string? KazananId) KapanisSonucu(Muzayede muzayede, Teklif? enYuksekTeklif)
        {
            if (enYuksekTeklif == null || !RezervKarsilandi(muzayede))
            {
                return (MuzayedeDurumu.Satilmadi, null);
            }
            return (MuzayedeDurumu.Satildi, enYuksekTeklif.KullaniciId);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var zamanlayici = new PeriodicTimer(KontrolAraligi);
            do
            {
                try
                {
                    await SuresiDolanlariKapatAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Bir hata servisi durdurmasın; bir sonraki turda tekrar denenir.
                    _logger.LogError(ex, "Süresi dolan müzayedeler kapatılırken hata oluştu.");
                }
            }
            while (await zamanlayici.WaitForNextTickAsync(stoppingToken));
        }

        private async Task SuresiDolanlariKapatAsync(CancellationToken iptal)
        {
            // BackgroundService tek örnek (singleton) çalışır, DbContext ise scoped.
            // Bu yüzden her turda yeni bir scope açıp DbContext'i oradan alıyoruz.
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AcikArtirmaPazaryeriDbContext>();

            var simdi = DateTime.UtcNow;
            var bitenler = await context.Muzayedeler
                .Where(m => m.Durum == MuzayedeDurumu.Aktif && m.BitisZamani <= simdi)
                .ToListAsync(iptal);

            foreach (var muzayede in bitenler)
            {
                var enYuksek = await context.Teklifler
                    .Where(t => t.MuzayedeId == muzayede.MuzayedeId)
                    .OrderByDescending(t => t.Tutar)
                    .FirstOrDefaultAsync(iptal);

                var (durum, kazananId) = KapanisSonucu(muzayede, enYuksek);
                muzayede.Durum = durum;
                muzayede.KazananId = kazananId;

                try
                {
                    await context.SaveChangesAsync(iptal);
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Okuduktan sonra son saniyede teklif geldi ve süre uzadı (Surum değişti).
                    // Bu müzayede kapatılmaz; bir sonraki turda güncel haliyle tekrar bakılır.
                    context.Entry(muzayede).State = EntityState.Detached;
                    continue;
                }

                _logger.LogInformation("Müzayede {Id} kapandı: {Durum}", muzayede.MuzayedeId, durum);

                // Sayfayı açık tutan herkes sonucu yenilemeden görsün.
                await _hub.Clients.Groups(MuzayedeHub.GrupAdi(muzayede.MuzayedeId), MuzayedeHub.GenelGrup).SendAsync("MuzayedeKapandi", new
                {
                    muzayedeId = muzayede.MuzayedeId,
                    durum = durum.ToString()
                }, iptal);
                if (kazananId != null)
                {
                    await _hub.Clients.User(kazananId).SendAsync("MuzayedeyiKazandiniz", new
                    {
                        muzayedeId = muzayede.MuzayedeId,
                        baslik = muzayede.Baslik,
                        tutar = muzayede.GuncelFiyat
                    }, iptal);
                }
            }
        }
    }
}
