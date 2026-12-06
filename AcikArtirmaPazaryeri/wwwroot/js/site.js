// Telefonda header menusunu ac / kapat
document.querySelectorAll('.menu-ac').forEach(function (dugme) {
    dugme.addEventListener('click', function () {
        var header = dugme.closest('.site-header');
        var acik = header.classList.toggle('acik');
        dugme.setAttribute('aria-expanded', acik ? 'true' : 'false');
        dugme.setAttribute('aria-label', acik ? 'Menüyü kapat' : 'Menüyü aç');
    });
});

// Gece modu: header düğmesi ve profildeki anahtar aynı işi yapar. Seçim localStorage'da hatırlanır.
function temaGuncelle() {
    var gece = document.documentElement.getAttribute('data-tema') === 'gece';
    document.querySelectorAll('[data-tema-dugme]').forEach(function (d) {
        d.setAttribute(d.getAttribute('role') === 'switch' ? 'aria-checked' : 'aria-pressed', gece ? 'true' : 'false');
    });
}
document.querySelectorAll('[data-tema-dugme]').forEach(function (dugme) {
    dugme.addEventListener('click', function () {
        var yeni = document.documentElement.getAttribute('data-tema') === 'gece' ? 'gunduz' : 'gece';
        document.documentElement.setAttribute('data-tema', yeni);
        try { localStorage.setItem('tema', yeni); } catch (e) { }
        temaGuncelle();
    });
});
temaGuncelle();

// Üst arama: "/" tuşu arama kutusuna götürür; dar ekranda büyüteç düğmesi kutuyu açar.
document.addEventListener('keydown', function (e) {
    var hedef = e.target.tagName;
    if (e.key !== '/' || hedef === 'INPUT' || hedef === 'TEXTAREA' || hedef === 'SELECT' || e.target.isContentEditable) return;
    var girdi = document.getElementById('ust-arama-girdi');
    if (!girdi) return;
    e.preventDefault();
    document.querySelector('.site-header').classList.add('arama-acik');
    girdi.focus();
});
document.querySelectorAll('.arama-ac').forEach(function (dugme) {
    dugme.addEventListener('click', function () {
        var header = dugme.closest('.site-header');
        var acik = header.classList.toggle('arama-acik');
        dugme.setAttribute('aria-expanded', acik ? 'true' : 'false');
        if (acik) document.getElementById('ust-arama-girdi').focus();
    });
});

// Sifre alanindaki "Goster / Gizle" dugmesi
document.querySelectorAll('[data-sifre-goster]').forEach(function (dugme) {
    var girdi = document.getElementById(dugme.getAttribute('data-sifre-goster'));
    if (!girdi) return;
    dugme.addEventListener('click', function () {
        var gizli = girdi.type === 'password';
        girdi.type = gizli ? 'text' : 'password';
        dugme.textContent = gizli ? 'Gizle' : 'Göster';
        dugme.setAttribute('aria-label', gizli ? 'Şifreyi gizle' : 'Şifreyi göster');
    });
});

// Kayit formunda sifre kurallarini yazarken isaretle
document.querySelectorAll('[data-sifre-kurallari]').forEach(function (girdi) {
    var liste = document.getElementById(girdi.getAttribute('data-sifre-kurallari'));
    if (!liste) return;
    var kontroller = {
        uzunluk: function (s) { return s.length >= 8; },
        rakam: function (s) { return /\d/.test(s); },
        kucuk: function (s) { return /[a-zçğıöşü]/.test(s); }
    };
    function guncelle() {
        liste.querySelectorAll('[data-kural]').forEach(function (madde) {
            var kontrol = kontroller[madde.getAttribute('data-kural')];
            madde.classList.toggle('tamam', !!kontrol && kontrol(girdi.value));
        });
    }
    girdi.addEventListener('input', guncelle);
    guncelle();
});

// Ana sayfadaki "Hoş geldin" bandini kapat
document.querySelectorAll('.karsilama-kapat').forEach(function (dugme) {
    dugme.addEventListener('click', function () {
        dugme.closest('.karsilama').hidden = true;
    });
});

// Sunucu saati ile tarayıcı saati arasındaki fark (ms). data-sunucu, sayfanın üretildiği andaki
// sunucu saatidir (body'de ve sayaçlarda). SignalR bağlanınca canli.js farkı daha hassas ölçer.
var sunucuSaatFarki = 0;
(function () {
    var kaynak = document.querySelector('[data-sunucu]');
    if (kaynak) sunucuSaatFarki = new Date(kaynak.getAttribute('data-sunucu')).getTime() - Date.now();
})();

// Ortak geri sayım: liste kartı, katalog satırı, detay paneli ve ana sayfa tahtası.
// <span class="geri-sayim" data-bitis="..." [data-baslangic="..."]>
// İçinde [data-sayac-kutu] varsa (detay paneli) 3 kutuya yazılır.
// data-durum-hedef="id" verilmişse o öğeye durum metni yazılır (data-durum-metinleri: açık|son 2 saat|başlamadı|bitti).
var SON_SAATLER = 2 * 3600;
function iki(n) { return String(n).padStart(2, '0'); }
function sureYazisi(kalan) {
    if (kalan >= 86400) {
        return Math.floor(kalan / 86400) + ' gün ' + Math.floor(kalan % 86400 / 3600) + ' sa';
    }
    return iki(Math.floor(kalan / 3600)) + ':' + iki(Math.floor(kalan % 3600 / 60)) + ':' + iki(kalan % 60);
}
function kutulariYaz(alan, kalan) {
    var kutular = alan.querySelectorAll('[data-sayac-kutu]');
    if (kutular.length !== 3) return false;
    var parcalar = kalan >= 86400
        ? [[Math.floor(kalan / 86400), 'GÜN'], [Math.floor(kalan % 86400 / 3600), 'SAAT'], [Math.floor(kalan % 3600 / 60), 'DAKİKA']]
        : [[Math.floor(kalan / 3600), 'SAAT'], [Math.floor(kalan % 3600 / 60), 'DAKİKA'], [kalan % 60, 'SANİYE']];
    kutular.forEach(function (kutu, i) {
        kutu.querySelector('.sayac-sayi').textContent = iki(Math.max(0, parcalar[i][0]));
        kutu.querySelector('.sayac-etiket').textContent = parcalar[i][1];
    });
    return true;
}
function geriSayimGuncelle() {
    var simdi = Date.now() + sunucuSaatFarki;
    document.querySelectorAll('[data-bitis]').forEach(function (alan) {
        var bitis = new Date(alan.getAttribute('data-bitis')).getTime();
        var baslangic = alan.hasAttribute('data-baslangic') ? new Date(alan.getAttribute('data-baslangic')).getTime() : 0;
        var durum; // 0 açık, 1 son 2 saat, 2 başlamadı, 3 bitti
        var kalan;
        if (simdi < baslangic) {
            durum = 2;
            kalan = Math.floor((baslangic - simdi) / 1000);
        } else {
            kalan = Math.floor((bitis - simdi) / 1000);
            durum = kalan <= 0 ? 3 : (kalan < SON_SAATLER ? 1 : 0);
        }

        if (!kutulariYaz(alan, Math.max(0, kalan))) {
            alan.textContent = durum === 3 ? 'Sona erdi' : (durum === 2 ? 'Başlamasına ' : '') + sureYazisi(kalan);
        }
        alan.classList.toggle('bitti', durum === 3);
        alan.classList.toggle('son-saatler', durum === 1);
        var kart = alan.closest('[data-sayac-kart]');
        if (kart) kart.classList.toggle('son-saatler', durum === 1);

        var hedef = alan.hasAttribute('data-durum-hedef') && document.getElementById(alan.getAttribute('data-durum-hedef'));
        if (hedef) {
            var metinler = (alan.getAttribute('data-durum-metinleri') || 'AÇIK|SON 2 SAAT|BAŞLAMADI|SONA ERDİ').split('|');
            hedef.textContent = metinler[durum];
            hedef.classList.toggle('son-saatler', durum === 1);
        }
    });

    // Sunucu saatini gösteren alanlar (ana sayfa tahtası)
    document.querySelectorAll('[data-sunucu-saat]').forEach(function (alan) {
        var t = new Date(simdi);
        alan.textContent = iki(t.getHours()) + ':' + iki(t.getMinutes()) + ':' + iki(t.getSeconds());
    });
}
if (document.querySelector('[data-bitis], [data-sunucu-saat]')) {
    geriSayimGuncelle();
    setInterval(geriSayimGuncelle, 1000);
}
