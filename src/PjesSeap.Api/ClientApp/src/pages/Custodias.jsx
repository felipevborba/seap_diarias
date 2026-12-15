import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import api from '@seap/api';
import { Permitido, usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Paginacao, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, hojeIso } from '@seap/lib/formato';
import { useDados, useUnidades } from '@seap/lib/useDados';
import { SITUACOES, SeloSituacao, useHospitais } from '../lib/custodia';

const ABAS = [{ valor: 'INTERNADO', rotulo: 'Internados' }, { valor: 'ENCERRADAS', rotulo: 'Altas, óbitos, alvarás e domiciliares' }];

/** Cadastro do custodiado: busca o detento pelo prontuário; se não houver, cadastra junto. */
function Internar({ aberto, onFechar, onSalvo }) {
  const avisar = useAviso();
  const hospitais = useHospitais();
  const unidades = useUnidades();
  const vazio = { prontuario: '', nome: '', unidadeId: '', localId: '', setor: '', dataEntrada: hojeIso(), observacao: '' };
  const [form, setForm] = useState(vazio);
  const [detento, setDetento] = useState(undefined); // undefined = não buscado; null = não encontrado
  const [erro, setErro] = useState('');
  const set = (k) => (e) => setForm({ ...form, [k]: e.target.value });
  const fechar = () => { setForm(vazio); setDetento(undefined); setErro(''); onFechar(); };

  const carregar = async () => {
    setErro('');
    if (!form.prontuario.trim()) return;
    const r = await api.get(`/api/detentos/prontuario/${encodeURIComponent(form.prontuario.trim())}`);
    if (!r.success) { setErro(r.message); return; }
    setDetento(r.data);
    if (r.data) setForm({ ...form, nome: r.data.nome, unidadeId: r.data.unidadeId || '' });
  };

  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.post('/api/custodias', {
      prontuario: form.prontuario, nome: detento ? null : form.nome, unidadeId: form.unidadeId ? Number(form.unidadeId) : null,
      localId: Number(form.localId), setor: form.setor, dataEntrada: form.dataEntrada, interior: null, observacao: form.observacao,
      pelaUnidade: !!form.pelaUnidade,
    });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    fechar();
    onSalvo(r.data);
  };

  return (
    <Modal aberto={aberto} titulo="Cadastrar custodiado" onFechar={fechar} largura="max-w-2xl"
      rodape={<><button type="button" className="btn-secundario" onClick={fechar}>Cancelar</button>
        <button type="submit" form="form-internar" className="btn-primario" disabled={detento === undefined}><Icone nome="save" /> Cadastrar</button></>}>
      <form id="form-internar" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-6 gap-form-element-gap">
        <Alerta className="sm:col-span-6">{erro}</Alerta>
        <Campo rotulo="Prontuário *" className="sm:col-span-3">
          <div className="flex gap-2">
            <input className="campo tabular" required inputMode="numeric" value={form.prontuario} autoFocus
              onChange={(e) => { setForm({ ...form, prontuario: e.target.value.replace(/\D/g, '') }); setDetento(undefined); }}
              onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); carregar(); } }} />
            <button type="button" className="btn-secundario shrink-0" onClick={carregar}><Icone nome="search" /> Carregar</button>
          </div>
        </Campo>
        <div className="sm:col-span-3 flex items-end pb-2">
          {detento && <Selo cor="verde">Detento já cadastrado</Selo>}
          {detento === null && <Selo cor="amarelo">Não encontrado: preencha para cadastrar</Selo>}
        </div>
        {detento?.custodiaAtivaId && (
          <Alerta tipo="aviso" className="sm:col-span-6">
            Este detento já está internado. <Link className="underline" to={`/custodias/${detento.custodiaAtivaId}`}>Abrir a custódia</Link> para transferir de hospital.
          </Alerta>
        )}
        {detento !== undefined && (
          <>
            <Campo rotulo="Nome do detento *" className="sm:col-span-4">
              <input className="campo uppercase" required disabled={!!detento} maxLength={255} value={form.nome} onChange={set('nome')} />
            </Campo>
            <Campo rotulo="Unidade de origem" className="sm:col-span-2">
              <select className="campo" value={form.unidadeId} onChange={set('unidadeId')}>
                <option value="">{detento?.unidade && !detento.unidadeId ? detento.unidade : 'Não informada'}</option>
                {unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
              </select>
            </Campo>
            <Campo rotulo="Hospital *" className="sm:col-span-4">
              <select className="campo" required value={form.localId} onChange={set('localId')}>
                <option value="">Escolha o hospital</option>
                {hospitais.map((h) => <option key={h.id} value={h.id}>{h.sigla ? `${h.sigla} - ${h.nome}` : h.nome}{h.interior ? ' (interior)' : ''}</option>)}
              </select>
            </Campo>
            <Campo rotulo="Data de entrada *" className="sm:col-span-2"><CampoData required max={hojeIso()} value={form.dataEntrada} onChange={set('dataEntrada')} /></Campo>
            <Campo rotulo="Setor" className="sm:col-span-6"><input className="campo" maxLength={255} value={form.setor} onChange={set('setor')} placeholder="Ex.: 7º andar, Enf 711 · Urgência · Sala vermelha" /></Campo>
            <Campo rotulo="Observação" className="sm:col-span-6"><input className="campo" maxLength={1000} value={form.observacao} onChange={set('observacao')} /></Campo>
            <label className="sm:col-span-6 inline-flex items-center gap-2"><input type="checkbox" checked={!!form.pelaUnidade} onChange={(e) => setForm({ ...form, pelaUnidade: e.target.checked })} /> Custodiado pela própria unidade prisional (entra no mapa, sem escala da Central)</label>
          </>
        )}
      </form>
    </Modal>
  );
}

/** Ações rápidas da lista: setor, transferência e saída. */
export function AcaoCustodia({ acao, custodia, onFechar, onSalvo }) {
  const avisar = useAviso();
  const hospitais = useHospitais();
  const [form, setForm] = useState({});
  const [erro, setErro] = useState('');
  const aberto = !!acao && !!custodia;
  const fechar = () => { setForm({}); setErro(''); onFechar(); };
  const set = (k) => (e) => setForm({ ...form, [k]: e.target.value });

  const salvar = async (e) => {
    e.preventDefault();
    const id = custodia.id;
    const r = acao === 'setor' ? await api.put(`/api/custodias/${id}/setor`, { setor: form.setor ?? custodia.setor })
      : acao === 'transferir' ? await api.post(`/api/custodias/${id}/transferencia`, { data: form.data || hojeIso(), localId: Number(form.localId), setor: form.setor })
        : await api.post(`/api/custodias/${id}/saida`, { situacao: form.situacao, data: form.data || hojeIso(), observacao: form.observacao });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    fechar();
    onSalvo();
  };

  const titulos = { setor: 'Informar setor', transferir: 'Transferir de hospital', saida: 'Registrar saída' };
  return (
    <Modal aberto={aberto} titulo={titulos[acao]} onFechar={fechar}
      rodape={<><button type="button" className="btn-secundario" onClick={fechar}>Cancelar</button>
        <button type="submit" form="form-acao" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
      {aberto && (
        <form id="form-acao" onSubmit={salvar} className="flex flex-col gap-form-element-gap">
          <p className="font-body-md text-body-md"><strong>{custodia.detento}</strong> · prontuário {custodia.prontuario} · {custodia.localSigla || custodia.local}</p>
          <Alerta>{erro}</Alerta>
          {acao === 'setor' && (
            <Campo rotulo="Setor"><input className="campo" autoFocus maxLength={255} value={form.setor ?? custodia.setor ?? ''} onChange={set('setor')} /></Campo>
          )}
          {acao === 'transferir' && (
            <>
              <Campo rotulo="Novo hospital *">
                <select className="campo" required value={form.localId || ''} onChange={set('localId')}>
                  <option value="">Escolha o hospital</option>
                  {hospitais.filter((h) => h.id !== custodia.localId).map((h) => <option key={h.id} value={h.id}>{h.sigla ? `${h.sigla} - ${h.nome}` : h.nome}</option>)}
                </select>
              </Campo>
              <Campo rotulo="Data da transferência *"><CampoData required min={custodia.dataEntrada} max={hojeIso()} value={form.data || hojeIso()} onChange={set('data')} /></Campo>
              <Campo rotulo="Setor no novo hospital"><input className="campo" maxLength={255} value={form.setor || ''} onChange={set('setor')} /></Campo>
            </>
          )}
          {acao === 'saida' && (
            <>
              <Campo rotulo="Situação *">
                <select className="campo" required value={form.situacao || ''} onChange={set('situacao')}>
                  <option value="">Escolha</option>
                  {SITUACOES.filter((s) => s.valor !== 'INTERNADO').map((s) => <option key={s.valor} value={s.valor}>{s.rotulo}</option>)}
                </select>
              </Campo>
              <Campo rotulo="Data *"><CampoData required min={custodia.dataEntrada} max={hojeIso()} value={form.data || hojeIso()} onChange={set('data')} /></Campo>
              <Campo rotulo="Observação"><input className="campo" maxLength={500} value={form.observacao || ''} onChange={set('observacao')} placeholder="Ex.: resgate pela unidade às 14h" /></Campo>
            </>
          )}
        </form>
      )}
    </Modal>
  );
}

export default function Custodias() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const hospitais = useHospitais();
  const [aba, setAba] = useState('INTERNADO');
  const [filtro, setFiltro] = useState({ busca: '', localId: '', de: '', ate: '' });
  const [pagina, setPagina] = useState(1);
  const params = { situacao: aba, busca: filtro.busca, localId: filtro.localId, de: filtro.de, ate: filtro.ate, page: pagina, pageSize: 50 };
  const { dados, carregando, erro, recarregar } = useDados('/api/custodias', params);
  const [internando, setInternando] = useState(false);
  const [acao, setAcao] = useState(null);
  const set = (k) => (e) => { setFiltro({ ...filtro, [k]: e.target.value }); setPagina(1); };
  const internados = aba === 'INTERNADO';

  return (
    <>
      <CabecalhoPagina titulo="Custódias hospitalares"
        subtitulo="Presos internados em hospitais: setor, transferência e saída. Cada movimentação fica na linha do tempo da custódia."
        acoes={<>
          <a className="btn-secundario" href="/custodias/mapa/imprimir" target="_blank" rel="noreferrer"><Icone nome="print" /> Mapa de custódias</a>
          <Permitido perfis={['ADMIN', 'OPERADOR']}><button type="button" className="btn-primario" onClick={() => setInternando(true)}><Icone nome="add" /> Cadastrar custodiado</button></Permitido>
        </>} />

      <div className="flex gap-1 mb-4 border-b border-outline-variant" role="tablist">
        {ABAS.map((a) => (
          <button key={a.valor} type="button" role="tab" aria-selected={aba === a.valor} onClick={() => { setAba(a.valor); setPagina(1); }}
            className={`px-4 py-2.5 -mb-px border-b-2 font-body-md text-body-md ${aba === a.valor ? 'border-primary text-primary font-semibold' : 'border-transparent text-on-surface-variant hover:text-on-surface'}`}>
            {a.rotulo}{aba === a.valor && dados ? ` (${dados.totalItems})` : ''}
          </button>
        ))}
      </div>

      <div className="cartao p-4 mb-4 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 items-end">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Detento</span>
          <input className="campo" value={filtro.busca} onChange={set('busca')} placeholder="Nome ou prontuário" /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Hospital</span>
          <select className="campo" value={filtro.localId} onChange={set('localId')}>
            <option value="">Todos</option>{hospitais.map((h) => <option key={h.id} value={h.id}>{h.sigla || h.nome}</option>)}
          </select></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">{internados ? 'Entrada de' : 'Saída de'}</span>
          <CampoData value={filtro.de} onChange={set('de')} /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">até</span>
          <CampoData value={filtro.ate} min={filtro.de} onChange={set('ate')} /></label>
      </div>

      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="local_hospital" texto={internados ? 'Nenhum preso internado com esses filtros.' : 'Nenhuma saída com esses filtros.'} /> : (
          <>
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead>
                  <tr><th>Unidade</th><th>Entrada</th><th>Hospital</th><th>Setor</th><th>Prontuário</th><th>Detento</th>
                    {internados ? <th className="text-right">Dias</th> : <><th>Situação</th><th>Saída</th></>}<th className="text-right">Ações</th></tr>
                </thead>
                <tbody>
                  {dados.items.map((c) => (
                    <tr key={c.id}>
                      <td className="whitespace-nowrap">{c.unidade || '—'}</td>
                      <td className="tabular whitespace-nowrap">{fmtData(c.dataEntrada)}</td>
                      <td>{c.localSigla ? <span title={c.local}>{c.localSigla}</span> : c.local}{c.interior && <span className="ml-1"><Selo>Interior</Selo></span>}{c.pelaUnidade && <span className="ml-1"><Selo cor="amarelo">Pela unidade</Selo></span>}</td>
                      <td className="max-w-[220px]">{c.setor || <span className="text-on-surface-variant">—</span>}</td>
                      <td className="tabular">{c.prontuario}</td>
                      <td className="font-semibold"><Link className="hover:underline" to={`/custodias/${c.id}`}>{c.detento}</Link></td>
                      {internados ? <td className="text-right tabular">{c.dias}</td> : <><td><SeloSituacao situacao={c.situacao} /></td><td className="tabular">{fmtData(c.dataSaida)}</td></>}
                      <td className="text-right whitespace-nowrap">
                        {internados && opera && (
                          <>
                            <button type="button" className="btn-icone" title="Informar setor" aria-label={`Informar setor de ${c.detento}`} onClick={() => setAcao({ tipo: 'setor', c })}><Icone nome="edit_location_alt" /></button>
                            <button type="button" className="btn-icone" title="Transferir de hospital" aria-label={`Transferir ${c.detento}`} onClick={() => setAcao({ tipo: 'transferir', c })}><Icone nome="swap_horiz" /></button>
                            <button type="button" className="btn-icone" title="Registrar saída (alta, óbito, alvará, domiciliar)" aria-label={`Registrar saída de ${c.detento}`} onClick={() => setAcao({ tipo: 'saida', c })}><Icone nome="logout" /></button>
                          </>
                        )}
                        <Link className="btn-icone" title="Detalhes e linha do tempo" aria-label={`Detalhes de ${c.detento}`} to={`/custodias/${c.id}`}><Icone nome="history" /></Link>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Paginacao pagina={dados.page} totalPaginas={dados.totalPages} totalItens={dados.totalItems} onMudar={setPagina} />
          </>
        )}
      </div>

      <Internar aberto={internando} onFechar={() => setInternando(false)} onSalvo={() => recarregar()} />
      <AcaoCustodia acao={acao?.tipo} custodia={acao?.c} onFechar={() => setAcao(null)} onSalvo={recarregar} />
    </>
  );
}
