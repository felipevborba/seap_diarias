import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, AutoComplete, CabecalhoPagina, Campo, Carregando, Icone, Modal, Paginacao, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { NovoBloqueio } from './Policiais';

const buscarPolicial = async (termo) => {
  const r = await api.get('/api/policiais/buscar', { termo });
  return r.success ? r.data : [];
};

export default function Bloqueios() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const [filtro, setFiltro] = useState({ busca: '', somenteVigentes: true, de: '', ate: '' });
  const [pagina, setPagina] = useState(1);
  const { dados, carregando, erro, recarregar } = useDados('/api/policiais/bloqueios', { ...filtro, page: pagina, pageSize: 50 });
  const [novo, setNovo] = useState(false);
  const [policial, setPolicial] = useState(null);
  const [liberando, setLiberando] = useState(null);
  const [motivo, setMotivo] = useState('');
  const [erroForm, setErroForm] = useState('');
  const set = (k) => (e) => { setFiltro({ ...filtro, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value }); setPagina(1); };

  const liberar = async (e) => {
    e.preventDefault();
    const r = await api.post(`/api/policiais/bloqueios/${liberando.id}/liberacao`, { motivo });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setLiberando(null);
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo="Bloqueios" subtitulo="Policiais impedidos de entrar na escala por um período. Liberações antecipadas ficam registradas, nada é apagado."
        acoes={opera && <button type="button" className="btn-primario" onClick={() => setNovo(true)}><Icone nome="block" /> Novo bloqueio</button>} />
      <div className="cartao p-4 mb-4 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 items-end">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Policial</span>
          <input className="campo" value={filtro.busca} onChange={set('busca')} placeholder="Nome, matrícula ou CPF" /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Período de</span><CampoData value={filtro.de} onChange={set('de')} /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">até</span><CampoData value={filtro.ate} min={filtro.de} onChange={set('ate')} /></label>
        <label className="inline-flex items-center gap-2 pb-2"><input type="checkbox" checked={filtro.somenteVigentes} onChange={set('somenteVigentes')} /> Só vigentes</label>
      </div>

      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="block" texto="Nenhum bloqueio com esses filtros." /> : (
          <>
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Policial</th><th>Período</th><th>Motivo</th><th>Situação</th><th>Registro</th>{opera && <th />}</tr></thead>
                <tbody>
                  {dados.items.map((b) => (
                    <tr key={b.id}>
                      <td><span className="font-semibold">{b.policial}</span>{b.matricula && <div className="font-label-md text-label-md text-on-surface-variant">Mat. {b.matricula}</div>}</td>
                      <td className="tabular whitespace-nowrap">{fmtData(b.inicio)} a {fmtData(b.fim)}<div className="font-label-md text-label-md text-on-surface-variant">{b.dias} dias</div></td>
                      <td className="max-w-md break-words">{b.motivo}</td>
                      <td>{b.liberadoEm ? <><Selo>Liberado</Selo><div className="font-label-md text-label-md text-on-surface-variant max-w-[220px]">{b.motivoLiberacao} ({b.liberadoPor})</div></> : b.vigente ? <Selo cor="vermelho">Vigente</Selo> : <Selo>Encerrado</Selo>}</td>
                      <td className="font-label-md text-label-md text-on-surface-variant whitespace-nowrap">{fmtDataHora(b.criadoEm)}<div>{b.criadoPor || (b.origem === 'LEGADO' ? 'sistema antigo' : '')}</div></td>
                      {opera && (
                        <td className="text-right">
                          {b.vigente && !b.liberadoEm && (
                            <button type="button" className="btn-secundario !py-1.5" onClick={() => { setErroForm(''); setMotivo(''); setLiberando(b); }}><Icone nome="lock_open" /> Liberar</button>
                          )}
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Paginacao pagina={dados.page} totalPaginas={dados.totalPages} totalItens={dados.totalItems} onMudar={setPagina} />
          </>
        )}
      </div>

      <Modal aberto={novo && !policial} titulo="Novo bloqueio" onFechar={() => setNovo(false)}>
        <Campo rotulo="Policial">
          <AutoComplete id="policial" valor={null} onSelecionar={(p) => { setPolicial(p); }} buscar={buscarPolicial}
            placeholder="Nome, matrícula ou CPF (mín. 2 caracteres)" rotuloSelecionado={(p) => p.nome}
            renderItem={(p) => (
              <div><div className="font-semibold">{p.nome}</div>
                <div className="font-label-md text-label-md text-on-surface-variant">{p.matricula ? `Mat. ${p.matricula}` : ''}{p.unidade ? ` · ${p.unidade}` : ''}{p.bloqueado ? ' · já bloqueado' : ''}</div></div>
            )} />
        </Campo>
      </Modal>
      <NovoBloqueio policial={policial} onFechar={() => { setPolicial(null); setNovo(false); }} onSalvo={recarregar} />

      <Modal aberto={!!liberando} titulo="Liberar bloqueio" onFechar={() => setLiberando(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setLiberando(null)}>Cancelar</button>
          <button type="submit" form="form-liberar" className="btn-primario"><Icone nome="lock_open" /> Liberar</button></>}>
        {liberando && (
          <form id="form-liberar" onSubmit={liberar} className="flex flex-col gap-form-element-gap">
            <p className="font-body-md text-body-md"><strong>{liberando.policial}</strong> · bloqueado de {fmtData(liberando.inicio)} a {fmtData(liberando.fim)}</p>
            <Alerta>{erroForm}</Alerta>
            <Campo rotulo="Motivo da liberação *"><input className="campo" required autoFocus maxLength={500} value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="Ex.: apresentou atestado médico" /></Campo>
          </form>
        )}
      </Modal>
    </>
  );
}
