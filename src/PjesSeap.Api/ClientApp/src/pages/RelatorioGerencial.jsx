import React, { useMemo, useState } from 'react';
import api from '@seap/api';
import { Alerta, Carregando, Icone, Vazio, useAviso } from '@seap/components/ui';
import { fmtMoeda, fmtNumero } from '@seap/lib/formato';
import { useDados, useUnidades } from '@seap/lib/useDados';
import MultiSelecao from '../lib/MultiSelecao';
import { useModalidades } from '../lib/modalidades';
import { MODOS_TODOS, SeletorPeriodo, descreverPeriodo, periodoInicial } from '../lib/periodo';

const ABAS = [['porUnidade', 'Por unidade'], ['porGerencia', 'Por gerência'], ['porModalidade', 'Por modalidade'], ['porMes', 'Por mês']];
const rotuloMes = (m) => (/^\d{4}-\d{2}$/.test(m) ? new Date(`${m}-15T12:00:00`).toLocaleDateString('pt-BR', { month: 'short', year: 'numeric' }) : m);

/** Parâmetros da API a partir do estado da tela (listas vazias = todas). */
export const paramsGerencial = (f) => ({
  de: f.periodo.de, ate: f.periodo.ate, base: f.base, unidadeIds: f.unidades, gerenciaIds: f.gerencias, modalidades: f.modalidades,
});

/** Tabela de resumo (usada na tela e na impressão). */
export function TabelaResumo({ dados, aba, compacta = false }) {
  const grupos = dados[aba];
  const cel = compacta ? 'border border-[#999] px-1.5 py-1' : '';
  if (!grupos.length) return <p>Nenhum PJES com esses filtros.</p>;
  return (
    <table className={compacta ? 'w-full border-collapse' : 'tabela'}>
      <thead>
        <tr className={compacta ? 'bg-[#e6e6e6] text-left' : ''}>
          <th className={cel}>{ABAS.find(([k]) => k === aba)[1].replace('Por ', '').replace(/^./, (c) => c.toUpperCase())}</th>
          {aba !== 'porModalidade' && dados.modalidades.map((m) => <th key={m.codigo} className={`${cel} text-right`}>{m.nome}</th>)}
          <th className={`${cel} text-right`}>Total</th><th className={`${cel} text-right`}>Valor</th>
        </tr>
      </thead>
      <tbody>
        {grupos.map((g) => (
          <tr key={g.rotulo} className={compacta ? 'break-inside-avoid' : ''}>
            <td className={cel}>{aba === 'porMes' ? rotuloMes(g.rotulo) : g.rotulo}</td>
            {aba !== 'porModalidade' && dados.modalidades.map((m) => <td key={m.codigo} className={`${cel} text-right tabular`}>{fmtNumero(g.porModalidade[m.codigo] || 0)}</td>)}
            <td className={`${cel} text-right tabular font-semibold`}>{fmtNumero(g.total)}</td>
            <td className={`${cel} text-right tabular whitespace-nowrap`}>{fmtMoeda(g.valor)}</td>
          </tr>
        ))}
        <tr className="font-semibold">
          <td className={cel}>Total</td>
          {aba !== 'porModalidade' && dados.modalidades.map((m) => <td key={m.codigo} className={`${cel} text-right tabular`}>{fmtNumero(grupos.reduce((s, g) => s + (g.porModalidade[m.codigo] || 0), 0))}</td>)}
          <td className={`${cel} text-right tabular`}>{fmtNumero(dados.total)}</td>
          <td className={`${cel} text-right tabular whitespace-nowrap`}>{fmtMoeda(dados.valor)}</td>
        </tr>
      </tbody>
    </table>
  );
}

/**
 * Relatório gerencial (pedido da Central, 02/12/2026): semana, mês, semestre, ano ou período livre; unidades
 * prisionais e/ou gerências; modalidades. Vazio = TODAS. Na tela, em Excel e para imprimir/PDF.
 */
export default function RelatorioGerencial() {
  const avisar = useAviso();
  const unidades = useUnidades();
  const gerencias = useDados('/api/gerencias').dados || [];
  const modalidades = useModalidades();
  const [f, setF] = useState({ periodo: periodoInicial(), base: 'EVENTO', unidades: [], gerencias: [], modalidades: [] });
  const [dados, setDados] = useState(null);
  const [aba, setAba] = useState('porUnidade');
  const [estado, setEstado] = useState({ carregando: false, erro: '', baixando: false });
  const opUnidades = useMemo(() => unidades.map((u) => ({ valor: u.id, rotulo: u.nome })), [unidades]);
  const opGerencias = useMemo(() => gerencias.map((g) => ({ valor: g.id, rotulo: g.sigla ? `${g.sigla} · ${g.nome}` : g.nome })), [gerencias]);
  const opModalidades = useMemo(() => modalidades.map((m) => ({ valor: m.codigo, rotulo: m.nome })), [modalidades]);

  const gerar = async () => {
    setEstado({ carregando: true, erro: '', baixando: false });
    const r = await api.get('/api/relatorios/gerencial', paramsGerencial(f));
    setEstado({ carregando: false, erro: r.success ? '' : r.message, baixando: false });
    setDados(r.success ? r.data : null);
  };
  const excel = async () => {
    setEstado((e) => ({ ...e, baixando: true }));
    const r = await api.download('/api/relatorios/gerencial/exportar', paramsGerencial(f), `pjes_gerencial_${f.periodo.de}_a_${f.periodo.ate}.xlsx`);
    setEstado((e) => ({ ...e, baixando: false }));
    if (!r.success) avisar(r.message, 'erro');
  };
  const imprimir = () => {
    const qs = new URLSearchParams();
    Object.entries(paramsGerencial(f)).forEach(([k, v]) => (Array.isArray(v) ? v.forEach((x) => qs.append(k, x)) : qs.append(k, v)));
    qs.append('titulo', descreverPeriodo(f.periodo));
    window.open(`/relatorios/gerencial/imprimir?${qs}`, '_blank', 'noopener');
  };

  return (
    <section className="cartao p-padding-card mb-gutter-grid">
      <h3 className="font-headline-sm text-headline-sm text-primary">Relatório gerencial</h3>
      <p className="font-body-md text-body-md text-on-surface-variant mb-4">Ex.: reforços do COTEL em outubro; custódias da CPFR no mês; apresentações de julho a novembro. Deixe em branco para TODAS.</p>
      <div className="flex flex-col gap-3 mb-4">
        <SeletorPeriodo valor={f.periodo} onChange={(periodo) => setF({ ...f, periodo })} modos={MODOS_TODOS} />
        <div className="flex flex-wrap items-end gap-3">
          <MultiSelecao rotulo="Unidades prisionais" opcoes={opUnidades} valores={f.unidades} onChange={(unidades) => setF({ ...f, unidades })} />
          <MultiSelecao rotulo="Gerências" opcoes={opGerencias} valores={f.gerencias} onChange={(g) => setF({ ...f, gerencias: g })} />
          <MultiSelecao rotulo="Modalidades" opcoes={opModalidades} valores={f.modalidades} onChange={(m) => setF({ ...f, modalidades: m })} />
          <label className="flex flex-col gap-1.5"><span className="rotulo">Unidade do PJES</span>
            <select className="campo !w-72" value={f.base} onChange={(e) => setF({ ...f, base: e.target.value })}>
              <option value="EVENTO">Onde aconteceu (reforço: unidade; custódia: unidade do preso)</option>
              <option value="LOTACAO">Lotação do policial</option>
            </select></label>
        </div>
        <div className="flex flex-wrap gap-2">
          <button type="button" className="btn-primario" onClick={gerar} disabled={estado.carregando}><Icone nome="query_stats" /> Gerar</button>
          <button type="button" className="btn-secundario" onClick={imprimir}><Icone nome="print" /> Imprimir ou PDF</button>
          <button type="button" className="btn-secundario" onClick={excel} disabled={estado.baixando}><Icone nome="download" /> {estado.baixando ? 'Gerando...' : 'Excel'}</button>
        </div>
      </div>
      <Alerta className="mb-3">{estado.erro}</Alerta>
      {estado.carregando ? <Carregando /> : dados && (!dados.total ? <Vazio icone="search_off" texto="Nenhum PJES com esses filtros." /> : (
        <>
          <p className="font-body-md text-body-md mb-1"><strong className="tabular">{fmtNumero(dados.total)}</strong> PJES · <strong className="tabular">{fmtMoeda(dados.valor)}</strong> · {fmtNumero(dados.policiais)} policiais · {descreverPeriodo(f.periodo)}</p>
          <p className="font-label-md text-label-md text-on-surface-variant mb-3">{dados.filtros}</p>
          <div className="flex flex-wrap gap-2 mb-3" role="tablist">
            {ABAS.map(([k, r]) => <button key={k} type="button" role="tab" aria-selected={aba === k} onClick={() => setAba(k)}
              className={`rounded-full border px-3 py-1 font-label-md text-label-md ${aba === k ? 'bg-primary text-on-primary border-primary' : 'border-outline-variant text-on-surface-variant hover:bg-surface-container-high'}`}>{r}</button>)}
          </div>
          <div className="overflow-x-auto"><TabelaResumo dados={dados} aba={aba} /></div>
        </>
      ))}
    </section>
  );
}
