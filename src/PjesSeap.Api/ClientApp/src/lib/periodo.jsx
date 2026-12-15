import React from 'react';
import { Icone } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';

// Filtro de período usado no portal (meus PJES) e nos relatórios de reforço: por mês, por ano ou de/até.
// O valor é { modo, mes: 'aaaa-mm', ano: número, de: 'aaaa-mm-dd', ate: 'aaaa-mm-dd' }; de/ate estão sempre prontos.

const dois = (n) => String(n).padStart(2, '0');
const iso = (d) => `${d.getFullYear()}-${dois(d.getMonth() + 1)}-${dois(d.getDate())}`;
const mesAtual = () => iso(new Date()).slice(0, 7);
const somarMes = (m, n) => { const [a, b] = m.split('-').map(Number); const d = new Date(a, b - 1 + n, 1); return `${d.getFullYear()}-${dois(d.getMonth() + 1)}`; };
const doMes = (m) => { const [a, b] = m.split('-').map(Number); return { de: iso(new Date(a, b - 1, 1)), ate: iso(new Date(a, b, 0)) }; };
const doAno = (a) => ({ de: `${a}-01-01`, ate: `${a}-12-31` });

export const periodoInicial = () => { const m = mesAtual(); return { modo: 'MES', mes: m, ano: Number(m.slice(0, 4)), ...doMes(m) }; };

const MODOS = [['MES', 'Mês'], ['ANO', 'Ano'], ['PERIODO', 'Período']];

/** Descrição curta do período escolhido, para títulos ("outubro de 2026", "2026", "01/10/2026 a 15/10/2026"). */
export function descreverPeriodo(p) {
  if (p.modo === 'MES') return new Date(`${p.mes}-15T12:00:00`).toLocaleDateString('pt-BR', { month: 'long', year: 'numeric' });
  if (p.modo === 'ANO') return String(p.ano);
  const br = (x) => x.split('-').reverse().join('/');
  return `${br(p.de)} a ${br(p.ate)}`;
}

export function SeletorPeriodo({ valor, onChange, anos = 5 }) {
  const ano = new Date().getFullYear();
  const mudarModo = (modo) => {
    if (modo === 'MES') onChange({ ...valor, modo, ...doMes(valor.mes) });
    else if (modo === 'ANO') onChange({ ...valor, modo, ...doAno(valor.ano) });
    else onChange({ ...valor, modo });
  };
  const mes = (m) => m && onChange({ ...valor, mes: m, ...doMes(m) });
  return (
    <div className="flex flex-wrap items-end gap-3">
      <div className="flex flex-col gap-1.5">
        <span className="rotulo">Filtrar por</span>
        <div className="inline-flex rounded-lg border border-outline-variant overflow-hidden" role="group" aria-label="Tipo de período">
          {MODOS.map(([m, r]) => (
            <button key={m} type="button" aria-pressed={valor.modo === m} onClick={() => mudarModo(m)}
              className={`px-3 py-2 font-label-md text-label-md ${valor.modo === m ? 'bg-primary text-on-primary' : 'bg-surface-container-lowest text-on-surface-variant hover:bg-surface-container-high'}`}>{r}</button>
          ))}
        </div>
      </div>
      {valor.modo === 'MES' && (
        <div className="flex items-end gap-1">
          <label className="flex flex-col gap-1.5"><span className="rotulo">Mês</span>
            <input type="month" className="campo !w-44" value={valor.mes} onChange={(e) => mes(e.target.value)} /></label>
          <button type="button" className="btn-icone" aria-label="Mês anterior" onClick={() => mes(somarMes(valor.mes, -1))}><Icone nome="chevron_left" /></button>
          <button type="button" className="btn-icone" aria-label="Próximo mês" onClick={() => mes(somarMes(valor.mes, 1))}><Icone nome="chevron_right" /></button>
        </div>
      )}
      {valor.modo === 'ANO' && (
        <label className="flex flex-col gap-1.5"><span className="rotulo">Ano</span>
          <select className="campo !w-32" value={valor.ano} onChange={(e) => onChange({ ...valor, ano: Number(e.target.value), ...doAno(e.target.value) })}>
            {Array.from({ length: anos }, (_, i) => ano - i).map((a) => <option key={a} value={a}>{a}</option>)}
          </select></label>
      )}
      {valor.modo === 'PERIODO' && (
        <>
          <label className="flex flex-col gap-1.5"><span className="rotulo">De</span>
            <CampoData value={valor.de} onChange={(e) => e.target.value && onChange({ ...valor, de: e.target.value, ate: valor.ate < e.target.value ? e.target.value : valor.ate })} /></label>
          <label className="flex flex-col gap-1.5"><span className="rotulo">Até</span>
            <CampoData value={valor.ate} min={valor.de} onChange={(e) => e.target.value && onChange({ ...valor, ate: e.target.value })} /></label>
        </>
      )}
    </div>
  );
}
