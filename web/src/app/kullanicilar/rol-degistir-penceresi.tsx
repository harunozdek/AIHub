"use client";

import { useActionState, useEffect, useEffectEvent, useRef, useState } from "react";
import { ModalPencere, PencereBasligi } from "@/components/modal-pencere";
import type { RoleRow, UserRow } from "@/lib/api-client";
import { rolDegistirAction, type ChangeRoleState } from "./actions";

const ikincil = "rounded border border-zinc-300 px-3 py-1 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";
const BASLIK = "rol-degistir-baslik";

/**
 * Kullanıcılar ekranında "Rolü değiştir" (Spec 0023, R-5, User experience 5). Yalnızca Süper Admin'e ve kendi satırı
 * dışında gösterilir; kural backend'dedir. Pencere modaldır; kapanınca odak açan düğmeye döner. Süper Admin rolü
 * seçiliyken uyarı görünür, ayrı bir onay adımı yoktur (E-4).
 */
export function RolDegistir({ kullanici, roller }: { kullanici: UserRow; roller: RoleRow[] }) {
  const pencereRef = useRef<HTMLDialogElement>(null);
  const dugmeRef = useRef<HTMLButtonElement>(null);
  const [acik, setAcik] = useState(false);
  const [isleniyor, setIsleniyor] = useState(false);

  function kapat() {
    pencereRef.current?.close();
  }

  function kapandi() {
    setAcik(false);
    setIsleniyor(false);
    dugmeRef.current?.focus();
  }

  return (
    <>
      <button ref={dugmeRef} type="button" onClick={() => setAcik(true)} aria-label={`${kullanici.userName}: Rolü değiştir`} className={ikincil}>
        Rolü değiştir
      </button>
      <ModalPencere pencereRef={pencereRef} acik={acik} baslikId={BASLIK} ilkOdak="input[name=roleId]:checked" kilitli={isleniyor} onKapandi={kapandi}>
        <PencereBasligi id={BASLIK} baslik="Rolü değiştir" onKapat={kapat} kapatKilitli={isleniyor} />
        <RolFormu kullanici={kullanici} roller={roller} onVazgec={kapat} onBitti={kapat} onIsleniyor={setIsleniyor} />
      </ModalPencere>
    </>
  );
}

function RolFormu({
  kullanici,
  roller,
  onVazgec,
  onBitti,
  onIsleniyor,
}: {
  kullanici: UserRow;
  roller: RoleRow[];
  onVazgec: () => void;
  onBitti: () => void;
  onIsleniyor: (isleniyor: boolean) => void;
}) {
  const [secili, setSecili] = useState(kullanici.roleId);
  const [state, action, pending] = useActionState<ChangeRoleState, FormData>(async (onceki, form) => {
    const sonuc = await rolDegistirAction(onceki, form);
    if (sonuc.done) onBitti();
    return sonuc;
  }, { deneme: 0 });
  const durumBildir = useEffectEvent(onIsleniyor);
  const superSecili = roller.find((r) => r.id === secili)?.isSuperAdmin === true;

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  return (
    <form action={action} aria-label="Rolü değiştir" className="grid gap-4">
      <input type="hidden" name="id" value={kullanici.id} />
      <fieldset className="grid gap-2">
        <legend className="mb-2 text-sm font-medium break-words">{kullanici.userName} için rol</legend>
        {roller.map((rol) => (
          <label key={rol.id} className="flex items-center gap-2 text-sm">
            <input type="radio" name="roleId" value={rol.id} checked={secili === rol.id} onChange={() => setSecili(rol.id)} />
            {rol.name}
          </label>
        ))}
      </fieldset>
      <div aria-live="polite">
        {superSecili && secili !== kullanici.roleId && (
          <p className="text-sm text-amber-900 dark:text-amber-200">Bu kullanıcı bütün yetkileri ve rol yönetimini alır.</p>
        )}
      </div>
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} px-4 py-2 disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Kaydet"}
        </button>
      </div>
    </form>
  );
}
