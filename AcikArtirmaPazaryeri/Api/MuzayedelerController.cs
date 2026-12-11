using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Api
{
    /// <summary>Müzayede Web API'si. Swagger: /swagger</summary>
    // [ApiController]: model doğrulaması otomatik yapılır; geçersiz girdide action'a hiç girilmeden 400 döner.
    [ApiController]
    [Route("api/muzayedeler")]
    [Produces("application/json")]
    public class MuzayedelerController : ControllerBase
    {
        private const int EnBuyukSayfaBoyutu = 50;

        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly UserManager<Kullanici> _userManager;
        private readonly IWebHostEnvironment _env;

        public MuzayedelerController(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager, IWebHostEnvironment env)
        {
            _context = context;
            _userManager = userManager;
            _env = env;
        }

        /// <summary>Yayındaki (Aktif) ilanları filtreleyip sayfa sayfa listeler.</summary>
        /// <param name="arama">Başlıkta ya da açıklamada geçen metin</param>
        /// <param name="kategoriId">Kategori; ana kategori verilirse alt kategorilerin ilanları da gelir</param>
        /// <param name="minFiyat">En az fiyat (güncel teklif, teklif yoksa başlangıç fiyatı)</param>
        /// <param name="maxFiyat">En çok fiyat</param>
        /// <param name="sehir">Şehir</param>
        /// <param name="urunDurumu">Sıfır, AzKullanilmis, IkinciEl</param>
        /// <param name="sayfa">Sayfa numarası (1'den başlar)</param>
        /// <param name="boyut">Sayfadaki ilan sayısı (en çok 50)</param>
        [HttpGet]
        [ProducesResponseType(typeof(SayfaliListeDto<MuzayedeOzetDto>), StatusCodes.Status200OK)]
        public async Task<ActionResult<SayfaliListeDto<MuzayedeOzetDto>>> Listele(
            string? arama, int? kategoriId, decimal? minFiyat, decimal? maxFiyat, string? sehir, UrunDurumu? urunDurumu,
            int sayfa = 1, int boyut = 12)
        {
            // Çok büyük sayfa numarasında (sayfa - 1) * boyut taşıp eksi olmasın diye üst sınır var.
            sayfa = Math.Clamp(sayfa, 1, 100_000);
            boyut = Math.Clamp(boyut, 1, EnBuyukSayfaBoyutu);

            var sorgu = _context.Muzayedeler.Where(m => m.Durum == MuzayedeDurumu.Aktif);
            if (kategoriId != null)
            {
                sorgu = sorgu.Where(m => m.KategoriId == kategoriId || m.Kategori.UstKategoriId == kategoriId);
            }
            if (!string.IsNullOrWhiteSpace(arama))
            {
                var aranan = $"%{arama.Trim()}%";
                sorgu = sorgu.Where(m => EF.Functions.ILike(m.Baslik, aranan) || EF.Functions.ILike(m.Aciklama, aranan));
            }
            if (minFiyat != null)
            {
                sorgu = sorgu.Where(m => (m.GuncelFiyat ?? m.BaslangicFiyati) >= minFiyat);
            }
            if (maxFiyat != null)
            {
                sorgu = sorgu.Where(m => (m.GuncelFiyat ?? m.BaslangicFiyati) <= maxFiyat);
            }
            if (!string.IsNullOrWhiteSpace(sehir))
            {
                sorgu = sorgu.Where(m => m.Sehir == sehir);
            }
            if (urunDurumu != null)
            {
                sorgu = sorgu.Where(m => m.UrunDurumu == urunDurumu);
            }

            var toplam = await sorgu.CountAsync();
            var kayitlar = await sorgu
                .OrderBy(m => m.BitisZamani)
                .Skip((sayfa - 1) * boyut)
                .Take(boyut)
                .Select(m => new MuzayedeOzetDto(
                    m.MuzayedeId,
                    m.Baslik,
                    m.Kategori.KategoriAdi,
                    m.Sehir,
                    m.UrunDurumu,
                    m.BaslangicFiyati,
                    m.GuncelFiyat,
                    m.Teklifler.Count,
                    m.BaslangicZamani,
                    m.BitisZamani,
                    m.MuzayedeResimleri.OrderByDescending(r => r.KapakMi).ThenBy(r => r.Sira).Select(r => r.DosyaYolu).FirstOrDefault()))
                .ToListAsync();

            return new SayfaliListeDto<MuzayedeOzetDto>(toplam, sayfa, boyut, kayitlar);
        }

        /// <summary>Tek ilanın ayrıntısı.</summary>
        /// <response code="404">İlan yok ya da yayında değil (yayında olmayanı sadece sahibi ve yönetici görür)</response>
        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(MuzayedeDetayDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MuzayedeDetayDto>> Getir(int id)
        {
            var m = await _context.Muzayedeler
                .Include(x => x.Kategori)
                .Include(x => x.Satici)
                .Include(x => x.Kazanan)
                .Include(x => x.MuzayedeResimleri)
                .FirstOrDefaultAsync(x => x.MuzayedeId == id);
            if (m == null || !GorebilirMi(m))
            {
                return NotFound();
            }

            var teklifSayisi = await _context.Teklifler.CountAsync(t => t.MuzayedeId == id);
            var satici = string.IsNullOrEmpty(m.Satici.FirmaAdi) ? $"{m.Satici.Ad} {m.Satici.Soyad}" : m.Satici.FirmaAdi;
            return new MuzayedeDetayDto(
                m.MuzayedeId,
                m.Baslik,
                m.Aciklama,
                m.KategoriId,
                m.Kategori.KategoriAdi,
                satici,
                m.Sehir,
                m.UrunDurumu,
                m.Durum,
                m.BaslangicFiyati,
                m.MinimumArtis,
                m.GuncelFiyat,
                TeklifServisi.EnAzTeklif(m),
                m.RezervFiyati != null,
                MuzayedeKapatmaServisi.RezervKarsilandi(m),
                teklifSayisi,
                m.BaslangicZamani,
                m.BitisZamani,
                m.Kazanan == null ? null : TeklifServisi.GizliAd(m.Kazanan),
                m.MuzayedeResimleri.OrderBy(r => r.Sira).Select(r => r.DosyaYolu).ToList());
        }

        /// <summary>İlanın teklif geçmişi (en yüksekten en düşüğe).</summary>
        [HttpGet("{id:int}/teklifler")]
        [ProducesResponseType(typeof(List<TeklifDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<TeklifDto>>> Teklifler(int id)
        {
            var m = await _context.Muzayedeler.FindAsync(id);
            if (m == null || !GorebilirMi(m))
            {
                return NotFound();
            }

            var teklifler = await _context.Teklifler
                .Include(t => t.Kullanici)
                .Where(t => t.MuzayedeId == id)
                .OrderByDescending(t => t.Tutar)
                .ToListAsync();
            return teklifler.Select(t => new TeklifDto(t.TeklifId, TeklifServisi.GizliAd(t.Kullanici), t.Tutar, t.Zaman)).ToList();
        }

        /// <summary>Yeni ilanı taslak olarak ekler (sadece Satıcı). Araç ilanları ekspertiz ve fotoğraf gerektirdiği için siteden eklenir.</summary>
        /// <response code="201">Eklendi; Location başlığında yeni ilanın adresi var</response>
        /// <response code="400">Doğrulama hatası</response>
        /// <response code="401">Giriş yapılmamış</response>
        /// <response code="403">Satıcı rolü yok</response>
        [HttpPost]
        [Authorize(Roles = "Satici")]
        [ProducesResponseType(typeof(MuzayedeDetayDto), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<ActionResult<MuzayedeDetayDto>> Ekle(MuzayedeGirdiDto girdi)
        {
            await KategoriDogrulaAsync(girdi.KategoriId);
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            var muzayede = new Muzayede
            {
                SaticiId = _userManager.GetUserId(User)!,
                Durum = MuzayedeDurumu.Taslak
            };
            GirdiyiAktar(girdi, muzayede);
            _context.Muzayedeler.Add(muzayede);
            await _context.SaveChangesAsync();

            var sonuc = await Getir(muzayede.MuzayedeId);
            return CreatedAtAction(nameof(Getir), new { id = muzayede.MuzayedeId }, sonuc.Value);
        }

        /// <summary>İlanı günceller. Sadece sahibi, sadece Taslak ya da Reddedildi durumundayken.</summary>
        /// <response code="204">Güncellendi</response>
        /// <response code="409">İlan onaya gönderilmiş, yayında ya da kapanmış</response>
        [HttpPut("{id:int}")]
        [Authorize(Roles = "Satici")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Guncelle(int id, MuzayedeGirdiDto girdi)
        {
            var muzayede = await _context.Muzayedeler.Include(m => m.Kategori).FirstOrDefaultAsync(m => m.MuzayedeId == id);
            if (muzayede == null)
            {
                return NotFound();
            }
            if (muzayede.SaticiId != _userManager.GetUserId(User))
            {
                return Forbid();
            }
            if (muzayede.Durum != MuzayedeDurumu.Taslak && muzayede.Durum != MuzayedeDurumu.Reddedildi)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict,
                    detail: "Sadece taslak ya da reddedilen ilan değiştirilebilir.");
            }
            // Araç ilanını araç olmayan kategoriye (ya da tersine) taşımak araç bilgilerini bozar.
            await KategoriDogrulaAsync(girdi.KategoriId, muzayede.Kategori.AracKategorisiMi);
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            GirdiyiAktar(girdi, muzayede);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        /// <summary>İlanı siler. Sahibi yayına çıkmamış ilanını, yönetici teklifsiz her ilanı silebilir.</summary>
        /// <response code="204">Silindi</response>
        /// <response code="409">İlana teklif verilmiş ya da ilan yayında</response>
        [HttpDelete("{id:int}")]
        [Authorize]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Sil(int id)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(id);
            if (muzayede == null)
            {
                return NotFound();
            }
            var yonetici = User.IsInRole("Yonetici");
            if (muzayede.SaticiId != _userManager.GetUserId(User) && !yonetici)
            {
                return Forbid();
            }
            if (await _context.Teklifler.AnyAsync(t => t.MuzayedeId == id))
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Teklif verilmiş ilan silinemez.");
            }
            var yayinda = muzayede.Durum is MuzayedeDurumu.Aktif or MuzayedeDurumu.Satildi or MuzayedeDurumu.Satilmadi;
            if (yayinda && !yonetici)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Yayına çıkmış ilanı sadece yönetici silebilir.");
            }

            // Resimler, araç detayları ve onay kayıtları veritabanında cascade ile silinir; yüklenen dosyalar da silinir.
            _context.Muzayedeler.Remove(muzayede);
            await _context.SaveChangesAsync();
            var klasor = Path.Combine(_env.WebRootPath, "uploads", "muzayede", id.ToString());
            if (Directory.Exists(klasor))
            {
                Directory.Delete(klasor, recursive: true);
            }
            return NoContent();
        }

        // Aktif ve kapanmış ilanları herkes, diğerlerini sadece sahibi ve yönetici görür (Detay sayfasıyla aynı kural).
        private bool GorebilirMi(Muzayede m)
        {
            var herkeseAcik = m.Durum is MuzayedeDurumu.Aktif or MuzayedeDurumu.Satildi or MuzayedeDurumu.Satilmadi;
            return herkeseAcik || m.SaticiId == _userManager.GetUserId(User) || User.IsInRole("Yonetici");
        }

        private async Task KategoriDogrulaAsync(int kategoriId, bool aracIlaniMi = false)
        {
            var kategori = await _context.Kategoriler.FindAsync(kategoriId);
            if (kategori == null)
            {
                ModelState.AddModelError(nameof(MuzayedeGirdiDto.KategoriId), "Kategori bulunamadı.");
            }
            else if (kategori.AracKategorisiMi != aracIlaniMi)
            {
                ModelState.AddModelError(nameof(MuzayedeGirdiDto.KategoriId), aracIlaniMi
                    ? "Araç ilanı araç olmayan bir kategoriye taşınamaz."
                    : "Araç ilanları ekspertiz ve fotoğraf gerektirdiği için siteden eklenir (Satıcı > İlan ekle).");
            }
        }

        private static void GirdiyiAktar(MuzayedeGirdiDto girdi, Muzayede m)
        {
            m.Baslik = girdi.Baslik;
            m.Aciklama = girdi.Aciklama;
            m.KategoriId = girdi.KategoriId;
            m.BaslangicFiyati = girdi.BaslangicFiyati;
            m.MinimumArtis = girdi.MinimumArtis;
            m.RezervFiyati = girdi.RezervFiyati;
            m.BaslangicZamani = girdi.BaslangicZamani!.Value.ToUniversalTime();
            m.BitisZamani = girdi.BitisZamani!.Value.ToUniversalTime();
            m.Sehir = girdi.Sehir;
            m.UrunDurumu = girdi.UrunDurumu;
        }
    }
}
