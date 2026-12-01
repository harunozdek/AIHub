"use client";

import { useEffect, type ReactNode, type RefObject } from "react";

/**
 * Panelin modal pencere kabuğu (Spec 0016, CB-2–CB-5; Spec 0017, AC-10). Native `<dialog>` + `showModal()`: açıkken arka
 * plan etkisizdir ve ekran okuyucudan gizlenir, Esc kapatır, dışarı tıklamak kapatmaz (plan 0016 risk 1). İçerik yalnızca
 * `acik` iken çizilir; içerik çizildikten sonra pencere modal açılır ve odak `ilkOdak` seçicisine gider. Bütün kapanışlar
 * `close` olayından geçer (`onKapandi`): odağı açan düğmeye döndürmek çağıranın işidir. Kapatmak için çağıran
 * `pencereRef.current.close()` çağırır. `kilitli` iken Esc pencereyi kapatmaz (işlem sürüyor).
 */
export function ModalPencere({
  pencereRef,
  acik,
  baslikId,
  ilkOdak,
  kilitli = false,
  onKapandi,
  children,
}: {
  pencereRef: RefObject<HTMLDialogElement | null>;
  acik: boolean;
  baslikId: string;
  /** Açılınca odaklanacak öğenin seçicisi. */
  ilkOdak: string;
  kilitli?: boolean;
  onKapandi: () => void;
  children: ReactNode;
}) {
  useEffect(() => {
    const pencere = pencereRef.current;
    if (!acik || !pencere || pencere.open) return;
    pencere.showModal();
    pencere.querySelector<HTMLElement>(ilkOdak)?.focus();
  }, [acik, ilkOdak, pencereRef]);

  /**
   * `close` olayı tarayıcıda kuyruktan, kapanıştan sonra gelir. Pencere bu arada yeniden açıldıysa (ör. Esc'den hemen
   * sonra klavyeyle yeniden açma) eski kapanışın olayı yeni açılışın içeriğini silmemelidir: açıkken gelen olay yok sayılır.
   */
  function kapandi(e: React.SyntheticEvent<HTMLDialogElement>) {
    if (e.currentTarget.open) return;
    onKapandi();
  }

  /** Kayıt sürerken Esc pencereyi kapatmaz (0016 review 1 F-1). */
  function iptalEdilince(e: React.SyntheticEvent<HTMLDialogElement>) {
    if (kilitli) e.preventDefault();
  }

  return (
    <dialog
      ref={pencereRef}
      aria-labelledby={baslikId}
      onClose={kapandi}
      onCancel={iptalEdilince}
      onKeyDown={tabDongusu}
      className="m-auto w-[min(32rem,calc(100vw-2rem))] rounded border border-zinc-300 bg-white p-4 text-zinc-900 backdrop:bg-black/50 dark:border-zinc-700 dark:bg-zinc-900 dark:text-zinc-100"
    >
      {acik && children}
    </dialog>
  );
}

/**
 * Tab pencerenin dışına çıkmaz (0016 CB-5): native modal arka planı etkisiz yapar ama son öğeden sonra odak tarayıcı
 * arayüzüne geçer. Son öğeden Tab ilkine, ilkinden Shift+Tab sonuncusuna döner.
 */
function tabDongusu(e: React.KeyboardEvent<HTMLDialogElement>) {
  if (e.key !== "Tab") return;
  const odaklanabilir = [...e.currentTarget.querySelectorAll<HTMLElement>("button, input")].filter((el) => !el.hasAttribute("disabled"));
  if (odaklanabilir.length === 0) return;
  const ilk = odaklanabilir[0];
  const son = odaklanabilir[odaklanabilir.length - 1];
  if (!e.shiftKey && document.activeElement === son) {
    e.preventDefault();
    ilk.focus();
  } else if (e.shiftKey && document.activeElement === ilk) {
    e.preventDefault();
    son.focus();
  }
}

/** Pencere başlık satırı: başlık ve × (Kapat). */
export function PencereBasligi({ id, baslik, onKapat, kapatKilitli = false }: { id: string; baslik: string; onKapat: () => void; kapatKilitli?: boolean }) {
  return (
    <div className="mb-4 flex items-center justify-between gap-2">
      <h2 id={id} className="text-lg font-semibold">{baslik}</h2>
      <button type="button" onClick={onKapat} disabled={kapatKilitli} aria-label="Kapat" className="h-10 w-10 shrink-0 rounded text-xl hover:bg-zinc-100 disabled:opacity-60 dark:hover:bg-zinc-800">
        <span aria-hidden="true">×</span>
      </button>
    </div>
  );
}
