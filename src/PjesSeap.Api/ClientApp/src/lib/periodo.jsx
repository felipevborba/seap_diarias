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
const doSemestre = (a, s) => (s === 1 ? { de: `${a}-01-01`, ate: `${a}-06-30` } : { de: `${a}-07-01`, ate: `${a}-12-31` });
/** Semana de segunda a domingo que contém a data. */
const daSemana = (dataIso) => {
  const d = new Date(`${dataIso}T12:00:00`);
  const seg = new Date(d); seg.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  const dom = new Date(seg); dom.setDate(seg.getDate() + 6);
  return { de: iso(seg), ate: iso(dom) };
};
const somarDias = (dataIso, n) => { const d = new Date(`${dataIso}T12:00:00`); d.setDate(d.getDate() + n); return iso(d); };

export const periodoInicial = () => {
  const m = mesAtual();
  return { modo: 'MES', mes: m, ano: Number(m.slice(0, 4)), semestre: Number(m.slice(5, 7)) <= 6 ? 1 : 2, semana: iso(new Date()), ...doMes(m) };
};

const ROTULOS = { SEMANA: 'Semana', MES: 'Mês', SEMESTRE: 'Semestre', ANO: 'Ano', PERIODO: 'Período' };
export const MODOS_PADRAO = ['MES', 'ANO', 'PERIODO'];
export const MODOS_TODOS = ['SEMANA', 'MES', 'SEMESTRE', 'ANO', 'PERIODO'];

/** Descrição curta do período escolhido, para títulos ("outubro de 2026", "2026", "01/10/2026 a 15/10/2026"). */
export function descreverPeriodo(p) {
  if (p.modo === 'MES') return new Date(`${p.mes}-15T12:00:00`).toLocaleDateString('pt-BR', { month: 'long', year: 'numeric' });
  if (p.modo === 'ANO') return String(p.ano);
  if (p.modo === 'SEMESTRE') return `${p.semestre}º semestre de ${p.ano}`;
  const br = (x) => x.split('-').reverse().join('/');
  return `${br(p.de)} a ${br(p.ate)}`;
}

export function SeletorPeriodo({ valor, onChange, anos = 5, modos = MODOS_PADRAO }) {
  const ano = new Date().getFullYear();
  const semestre = valor.semestre || 1;
  const semana = valor.semana || iso(new Date());
  const mudarModo = (modo) => {
    if (modo === 'MES') onChange({ ...valor, modo, ...doMes(valor.mes) });
    else if (modo === 'ANO') onChange({ ...valor, modo, ...doAno(valor.ano) });
    else if (modo === 'SEMESTRE') onChange({ ...valor, modo, semestre, ...doSemestre(valor.ano, semestre) });
    else if (modo === 'SEMANA') onChange({ ...valor, modo, semana, ...daSemana(semana) });
    else onChange({ ...valor, modo });
  };
  const anosOpcoes = Array.from({ length: anos }, (_, i) => ano - i);
  const mes = (m) => m && onChange({ ...valor, mes: m, ...doMes(m) });
  return (
    <div className="flex flex-wrap items-end gap-3">
      <div className="flex flex-col gap-1.5">
        <span className="rotulo">Filtrar por</span>
        <div className="inline-flex rounded-lg border border-outline-variant overflow-hidden" role="group" aria-label="Tipo de período">
          {modos.map((m) => [m, ROTULOS[m]]).map(([m, r]) => (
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
      {valor.modo === 'SEMANA' && (
        <div className="flex items-end gap-1">
          <label className="flex flex-col gap-1.5"><span className="rotulo">Semana que contém</span>
            <CampoData value={semana} onChange={(e) => e.target.value && onChange({ ...valor, semana: e.target.value, ...daSemana(e.target.value) })} /></label>
          <button type="button" className="btn-icone" aria-label="Semana anterior" onClick={() => { const s = somarDias(semana, -7); onChange({ ...valor, semana: s, ...daSemana(s) }); }}><Icone nome="chevron_left" /></button>
          <button type="button" className="btn-icone" aria-label="Próxima semana" onClick={() => { const s = somarDias(semana, 7); onChange({ ...valor, semana: s, ...daSemana(s) }); }}><Icone nome="chevron_right" /></button>
          <span className="font-label-md text-label-md text-on-surface-variant pb-2.5 pl-2">{valor.de.split('-').reverse().join('/')} a {valor.ate.split('-').reverse().join('/')}</span>
        </div>
      )}
      {valor.modo === 'SEMESTRE' && (
        <>
          <label className="flex flex-col gap-1.5"><span className="rotulo">Semestre</span>
            <select className="campo !w-36" value={semestre} onChange={(e) => onChange({ ...valor, semestre: Number(e.target.value), ...doSemestre(valor.ano, Number(e.target.value)) })}>
              <option value={1}>1º (jan–jun)</option><option value={2}>2º (jul–dez)</option>
            </select></label>
          <label className="flex flex-col gap-1.5"><span className="rotulo">Ano</span>
            <select className="campo !w-28" value={valor.ano} onChange={(e) => onChange({ ...valor, ano: Number(e.target.value), ...doSemestre(Number(e.target.value), semestre) })}>
              {anosOpcoes.map((a) => <option key={a} value={a}>{a}</option>)}
            </select></label>
        </>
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
