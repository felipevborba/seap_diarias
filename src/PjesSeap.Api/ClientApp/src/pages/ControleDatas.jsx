import React, { useState } from 'react';
import { CabecalhoPagina, Alerta, Carregando, Paginacao, Selo, Vazio } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora, hojeIso } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { TIPOS_EVENTO, isoMais, rotuloTurno } from '../lib/custodia';

// Prova de que o policial se ofereceu: data e hora em que cada disponibilidade foi lançada (ou retirada).
export default function ControleDatas() {
  const [filtro, setFiltro] = useState({ busca: '', de: hojeIso(), ate: isoMais(30), tipo: '', incluirCanceladas: false });
  const [pagina, setPagina] = useState(1);
  const { dados, carregando, erro } = useDados('/api/escala/disponibilidades', { ...filtro, page: pagina, pageSize: 50 });
  const set = (k) => (e) => { setFiltro({ ...filtro, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value }); setPagina(1); };

  return (
    <>
      <CabecalhoPagina titulo="Controle de datas" subtitulo="Datas que os policiais lançaram para trabalhar, com a data e a hora do envio. Só é escalado quem lançou data." />
      <div className="cartao p-4 mb-4 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3 items-end">
        <label className="flex flex-col gap-1.5 lg:col-span-2"><span className="rotulo">Policial</span>
          <input className="campo" value={filtro.busca} onChange={set('busca')} placeholder="Nome ou matrícula" /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">De</span><CampoData value={filtro.de} onChange={set('de')} /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Até</span><CampoData value={filtro.ate} min={filtro.de} onChange={set('ate')} /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Tipo</span>
          <select className="campo" value={filtro.tipo} onChange={set('tipo')}><option value="">Todos</option><option value="CUSTODIA">Custódia</option><option value="APRESENTACAO">Apresentação</option></select></label>
        <label className="inline-flex items-center gap-2 lg:col-span-5"><input type="checkbox" checked={filtro.incluirCanceladas} onChange={set('incluirCanceladas')} /> Incluir datas retiradas pelo policial</label>
      </div>
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="event_note" texto="Nenhuma data lançada com esses filtros." /> : (
          <>
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Data</th><th>Turno</th><th>Tipo</th><th>Policial</th><th>Regiões / fóruns</th><th>Lançada em</th><th>Situação</th></tr></thead>
                <tbody>
                  {dados.items.map((d) => (
                    <tr key={d.id} className={d.canceladoEm ? 'opacity-60' : ''}>
                      <td className="tabular whitespace-nowrap">{fmtData(d.data)}</td>
                      <td>{rotuloTurno(d.turno)}</td>
                      <td>{TIPOS_EVENTO[d.tipo]}</td>
                      <td><span className="font-semibold">{d.policial}</span>{d.matricula && <div className="font-label-md text-label-md text-on-surface-variant">Mat. {d.matricula}</div>}</td>
                      <td className="max-w-[260px]">{(d.tipo === 'CUSTODIA' ? d.regioes : d.foruns).join(', ')}</td>
                      <td className="tabular whitespace-nowrap">{fmtDataHora(d.criadoEm)}</td>
                      <td>{d.canceladoEm ? <Selo>Retirada em {fmtDataHora(d.canceladoEm)}</Selo> : d.escalado ? <Selo cor="verde">Escalado</Selo> : <Selo cor="azul">Disponível</Selo>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Paginacao pagina={dados.page} totalPaginas={dados.totalPages} totalItens={dados.totalItems} onMudar={setPagina} />
          </>
        )}
      </div>
    </>
  );
}
