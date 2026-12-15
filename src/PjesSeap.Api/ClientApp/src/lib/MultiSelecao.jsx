import React, { useMemo, useRef, useState } from 'react';
import { Icone } from '@seap/components/ui';

/**
 * Seleção de vários itens com busca. Nenhum marcado = "Todas" (o filtro não restringe), como pede a Central
 * ("opção GERAL ou TODOS"). opcoes: [{ valor, rotulo }]; valores: array dos marcados.
 */
export default function MultiSelecao({ rotulo, opcoes, valores, onChange, todas = 'Todas', largura = '!w-64' }) {
  const [busca, setBusca] = useState('');
  const ref = useRef(null);
  const filtradas = useMemo(() => {
    const t = busca.trim().toLowerCase();
    return t ? opcoes.filter((o) => o.rotulo.toLowerCase().includes(t)) : opcoes;
  }, [busca, opcoes]);
  const marcar = (v) => onChange(valores.includes(v) ? valores.filter((x) => x !== v) : [...valores, v]);
  const resumo = !valores.length ? todas
    : valores.length === 1 ? opcoes.find((o) => o.valor === valores[0])?.rotulo || '1 selecionada' : `${valores.length} selecionadas`;
  return (
    <div className="flex flex-col gap-1.5">
      <span className="rotulo">{rotulo}</span>
      <details ref={ref} className="relative">
        <summary className={`campo ${largura} cursor-pointer list-none flex items-center justify-between gap-2`}>
          <span className="truncate">{resumo}</span><Icone nome="expand_more" />
        </summary>
        <div className="absolute z-30 mt-1 w-80 max-w-[90vw] rounded-lg border border-outline-variant bg-surface-container-lowest shadow-lg p-2">
          {opcoes.length > 8 && <input className="campo mb-2" placeholder="Buscar" value={busca} onChange={(e) => setBusca(e.target.value)} aria-label={`Buscar em ${rotulo}`} />}
          <button type="button" className="w-full text-left px-2 py-1.5 rounded hover:bg-surface-container-high font-semibold" onClick={() => { onChange([]); ref.current?.removeAttribute('open'); }}>
            {todas} {!valores.length && <Icone nome="check" className="align-middle text-primary" />}
          </button>
          <ul className="max-h-64 overflow-y-auto">
            {filtradas.map((o) => (
              <li key={o.valor}>
                <label className="flex items-center gap-2 px-2 py-1.5 rounded hover:bg-surface-container-high cursor-pointer">
                  <input type="checkbox" checked={valores.includes(o.valor)} onChange={() => marcar(o.valor)} /> <span>{o.rotulo}</span>
                </label>
              </li>
            ))}
            {!filtradas.length && <li className="px-2 py-1.5 text-on-surface-variant">Nada encontrado.</li>}
          </ul>
        </div>
      </details>
    </div>
  );
}
