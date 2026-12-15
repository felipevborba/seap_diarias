import React from 'react';
import { Link } from 'react-router-dom';
import { getUsuario } from '@seap/api';
import { CabecalhoPagina, Carregando, Icone, Selo } from '@seap/components/ui';
import { BarrasHorizontais, Indicador } from '@seap/components/ui/Graficos';
import { fmtData, fmtMoeda, fmtNumero } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { inicioMesIso } from '../lib/custodia';
import { CalendarioPlantao } from '../lib/informativo';

/** PJES por dia no mês (barras empilhadas simples, sem biblioteca). */
function PorDia({ dias }) {
  const max = Math.max(1, ...dias.map((d) => d.custodia + d.apresentacao + d.reforco + d.fiscalizacao));
  const cores = [['custodia', '#2f62b8', 'Custódia'], ['apresentacao', '#7a9be0', 'Apresentação'], ['reforco', '#e0a23b', 'Reforço'], ['fiscalizacao', '#6b7280', 'Fiscalização e outras']];
  return (
    <section className="cartao p-padding-card">
      <h3 className="font-body-lg text-body-lg font-semibold">PJES por dia no mês</h3>
      <div className="flex flex-wrap gap-3 mt-1 mb-3">
        {cores.map(([, cor, r]) => <span key={r} className="inline-flex items-center gap-1 font-label-md text-label-md text-on-surface-variant"><span className="w-3 h-3 rounded-sm" style={{ background: cor }} />{r}</span>)}
      </div>
      <div className="flex items-end gap-[3px] h-40" role="img" aria-label="PJES por dia">
        {dias.map((d) => {
          const total = d.custodia + d.apresentacao + d.reforco + d.fiscalizacao;
          return (
            <div key={d.data} className="flex-1 flex flex-col justify-end h-full" title={`${fmtData(d.data)}: ${total} PJES`}>
              {cores.map(([k, cor]) => d[k] > 0 && <div key={k} style={{ height: `${(d[k] / max) * 100}%`, background: cor }} />)}
            </div>
          );
        })}
      </div>
      <div className="flex justify-between font-label-md text-label-md text-on-surface-variant mt-1"><span>{fmtData(dias[0]?.data).slice(0, 5)}</span><span>{fmtData(dias[dias.length - 1]?.data).slice(0, 5)}</span></div>
    </section>
  );
}

export default function Inicio() {
  const u = getUsuario() || {};
  const { dados: r } = useDados('/api/custodias/resumo');
  const { dados: p } = useDados('/api/relatorios/painel', { mes: inicioMesIso() });
  const { dados: plantao } = useDados('/api/sobreaviso/hoje');
  return (
    <>
      <CabecalhoPagina titulo={`Olá, ${(u.nome || '').split(' ')[0]}`} subtitulo="PJES · Central de Custódia da SEAP."
        acoes={<Link to="/escala" className="btn-primario"><Icone nome="calendar_month" /> Escala de amanhã</Link>} />
      {!r || !p ? <Carregando /> : (
        <div className="flex flex-col gap-gutter-grid">
          <div className="grid grid-cols-1 md:grid-cols-3 gap-gutter-grid">
            <Link to="/escala" className="cartao p-padding-card hover:border-primary md:col-span-2">
              <p className="rotulo">Escala de amanhã · {fmtData(p.amanha.data)}</p>
              <div className="flex flex-wrap gap-2 my-2">
                <Selo cor={p.amanha.custodiaPublicada ? 'verde' : 'amarelo'}>Custódias {p.amanha.custodiaPublicada ? 'publicadas' : 'não publicadas'}</Selo>
                <Selo cor={p.amanha.apresentacaoPublicada ? 'verde' : 'amarelo'}>Apresentações {p.amanha.apresentacaoPublicada ? 'publicadas' : 'não publicadas'}</Selo>
              </div>
              <p className="font-body-md text-body-md">{fmtNumero(p.amanha.escalados)} policiais escalados · <strong className={p.amanha.postosLivres ? 'text-error' : ''}>{fmtNumero(p.amanha.postosLivres)} postos livres</strong> nas custódias · {fmtNumero(p.amanha.vagasAbertas + p.amanha.vagasAtivas)} vagas emergenciais ({fmtNumero(p.amanha.vagasAtivas)} visíveis)</p>
            </Link>
            <Link to="/sobreaviso" className="cartao p-padding-card hover:border-primary">
              <p className="rotulo">Sobreaviso de hoje</p>
              {plantao ? <><p className="font-body-lg text-body-lg font-semibold">{plantao.responsavel}</p><p className="font-body-md text-body-md">{plantao.telefone}</p></>
                : <p className="font-body-md text-body-md text-on-surface-variant">Não registrado.</p>}
            </Link>
          </div>
          <div className="grid grid-cols-2 xl:grid-cols-6 gap-gutter-grid">
            <Link to="/cotas" className="col-span-2"><Indicador destaque rotulo="PJES no mês" valor={fmtNumero(p.total)} detalhe={`Teto ${fmtNumero(p.teto)} · saldo ${fmtNumero(p.saldo)}${p.servicoOrdinario ? ` · fora do teto: ${fmtNumero(p.servicoOrdinario)} de serviço ordinário` : ''}`} /></Link>
            <Indicador rotulo="Custódias" valor={fmtNumero(p.custodia)} />
            <Indicador rotulo="Apresentações" valor={fmtNumero(p.apresentacao)} />
            <Indicador rotulo="Reforços" valor={fmtNumero(p.reforco)} />
            <Indicador rotulo="Policiais" valor={fmtNumero(p.policiais)} detalhe="Com PJES no mês" />
          </div>
          <Link to="/modalidades" className="block"><Indicador rotulo="Valor dos PJES no mês" valor={fmtMoeda(p.valorTotal)}
            detalhe={p.porModalidade.filter((m) => m.quantidade).map((m) => `${m.rotulo}: ${fmtNumero(m.quantidade)}`).join(' · ') || 'Pelo valor vigente na data de cada PJES'} /></Link>
          <CalendarioPlantao url="/api/sobreaviso/informativo" urlImpressao="/informativo/imprimir" />
          <PorDia dias={p.porDia} />
          <div className="grid grid-cols-1 xl:grid-cols-3 gap-gutter-grid">
            <BarrasHorizontais titulo="Presos internados por hospital" subtitulo={`${fmtNumero(r.internados)} internados · ${fmtNumero(r.capital)} na capital, ${fmtNumero(r.interior)} no interior`}
              dados={r.porHospital.map((h) => ({ rotulo: h.local, valor: h.quantidade }))} total={r.internados} contagem />
            <BarrasHorizontais titulo="PJES por lotação do policial" subtitulo="10 maiores no mês" dados={p.porLotacao.map((x) => ({ rotulo: x.rotulo, valor: x.quantidade }))} total={p.total} contagem />
            <BarrasHorizontais titulo="PJES por local" subtitulo="Hospitais e fóruns, 10 maiores no mês" dados={p.porLocal.map((x) => ({ rotulo: x.rotulo, valor: x.quantidade }))} total={p.total} contagem />
          </div>
        </div>
      )}
    </>
  );
}
