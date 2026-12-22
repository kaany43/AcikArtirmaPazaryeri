using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Servisler
{
    // appsettings.Development.json: "OrnekHareket". Development dışında Acik her zaman false olur (Program.cs).
    public class OrnekHareketAyarlari
    {
        public bool Acik { get; set; }
        public int EnAzSaniye { get; set; } = 8;
        public int EnCokSaniye { get; set; } = 25;
    }

    // Gösterim için: birkaç saniyede bir, rastgele bir örnek alıcı adına örnek bir ilana teklif verir.
    // Teklif TeklifServisi üzerinden gider; kurallar, otomatik teklifler ve canlı yayın gerçek tekliftekiyle aynıdır.
    public class OrnekHareketServisi : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHostEnvironment _ortam;
        private readonly OrnekHareketAyarlari _ayarlar;
        private readonly ILogger<OrnekHareketServisi> _logger;

        public OrnekHareketServisi(IServiceScopeFactory scopeFactory, IHostEnvironment ortam,
            OrnekHareketAyarlari ayarlar, ILogger<OrnekHareketServisi> logger)
        {
            _scopeFactory = scopeFactory;
            _ortam = ortam;
            _ayarlar = ayarlar;
            _logger = logger;
        }

        // Bitişi yakın ilanın seçilme şansı daha yüksek: 1 saat kalan ilan, 5 gün kalandan yaklaşık 18 kat ağır basar.
        public static double Agirlik(TimeSpan kalan) => 1 / (kalan.TotalHours + 6);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(_ayarlar.EnAzSaniye, _ayarlar.EnCokSaniye + 1)), stoppingToken);
                try
                {
                    await BirTeklifVerAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Örnek teklif verilirken hata oluştu.");
                }
            }
        }

        private async Task BirTeklifVerAsync(CancellationToken iptal)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AcikArtirmaPazaryeriDbContext>();
            var (saticiIdleri, aliciIdleri) = await OrnekIlanSeed.KimlikleriGetirAsync(context, _ortam.ContentRootPath);

            // Son 2 dakikadaki ilanlara dokunulmaz: her teklif süreyi uzatacağı için ilan kapanamazdı.
            var simdi = DateTime.UtcNow;
            var enErkenBitis = simdi + TeklifServisi.SonDakikaSuresi;
            var ilanlar = await context.Muzayedeler
                .AsNoTracking()
                .Where(m => saticiIdleri.Contains(m.SaticiId) && m.Durum == MuzayedeDurumu.Aktif
                    && m.BaslangicZamani <= simdi && m.BitisZamani > enErkenBitis)
                .ToListAsync(iptal);

            var adaylar = ilanlar
                .Select(m => (Ilan: m, Tutar: OrnekTeklifUretici.SiradakiTutar(m, OrnekTeklifUretici.FiyatTavani(m), Random.Shared)))
                .Where(a => a.Tutar != null)
                .ToList();
            if (adaylar.Count == 0)
            {
                return;
            }

            var secim = Random.Shared.NextDouble() * adaylar.Sum(a => Agirlik(a.Ilan.BitisZamani - simdi));
            var secilen = adaylar[^1];
            foreach (var a in adaylar)
            {
                secim -= Agirlik(a.Ilan.BitisZamani - simdi);
                if (secim <= 0)
                {
                    secilen = a;
                    break;
                }
            }

            // Öndeki kişi kendini geçmez; otomatik teklifi olan da ayrıca elle teklif vermez.
            var ilanId = secilen.Ilan.MuzayedeId;
            var lider = await context.Teklifler.Where(t => t.MuzayedeId == ilanId)
                .OrderByDescending(t => t.Tutar).Select(t => t.KullaniciId).FirstOrDefaultAsync(iptal);
            var otomatikler = await context.OtomatikTeklifler.Where(o => o.MuzayedeId == ilanId)
                .Select(o => o.KullaniciId).ToListAsync(iptal);
            var alicilar = aliciIdleri.Where(id => id != lider && !otomatikler.Contains(id)).ToList();
            if (alicilar.Count == 0)
            {
                return;
            }

            var teklifServisi = scope.ServiceProvider.GetRequiredService<TeklifServisi>();
            var sonuc = await teklifServisi.TeklifVerAsync(ilanId, alicilar[Random.Shared.Next(alicilar.Count)], secilen.Tutar!.Value);
            _logger.LogDebug("Örnek teklif, ilan {Id}: {Mesaj}", ilanId, sonuc.Mesaj);
        }
    }
}
