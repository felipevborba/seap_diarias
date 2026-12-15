import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, AutoComplete, CabecalhoPagina, Campo, Carregando, Icone, Modal, Paginacao, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtCpf, fmtData, hojeIso } from '@seap/lib/formato';
import { useDados, useUnidades } from '@seap/lib/useDados';
import { PLANTOES, SeloEscala, buscarPolicial, descreverEvento, fimMesIso, inicioMesIso, rotuloPlantao, rotuloTurno } from '../lib/custodia';

/** Bloqueio de um policial (usado aqui e na lista de bloqueios). */
export function NovoBloqueio({ policial, onFechar, onSalvo }) {
  const avisar = useAviso();
  const [form, setForm] = useState({ motivo: '', inicio: hojeIso(), dias: '15' });
  const [erro, setErro] = useState('');
  const fechar = () => { setForm({ motivo: '', inicio: hojeIso(), dias: '15' }); setErro(''); onFechar(); };
  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.post('/api/policiais/bloqueios', { servidorId: policial.id, motivo: form.motivo, inicio: form.inicio, dias: Number(form.dias) });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    fechar();
    onSalvo();
  };
  return (
    <Modal aberto={!!policial} titulo="Bloquear policial" onFechar={fechar}
      rodape={<><button type="button" className="btn-secundario" onClick={fechar}>Cancelar</button>
        <button type="submit" form="form-bloqueio" className="btn-perigo"><Icone nome="block" /> Bloquear</button></>}>
      {policial && (
        <form id="form-bloqueio" onSubmit={salvar} className="grid grid-cols-2 gap-form-element-gap">
          <p className="col-span-2 font-body-md text-body-md"><strong>{policial.nome}</strong>{policial.matricula ? ` · Mat. ${policial.matricula}` : ''}</p>
          <Alerta className="col-span-2">{erro}</Alerta>
          <Alerta tipo="info" className="col-span-2">Bloqueado não entra na escala no período, mas ainda pode assumir vaga emergencial.</Alerta>
          <Campo rotulo="Motivo *" className="col-span-2">
            <textarea className="campo min-h-[80px]" required maxLength={1000} value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })}
              placeholder="Ex.: faltou à custódia de 07/08 (noite) no HR sem comunicar" />
          </Campo>
          <Campo rotulo="A partir de *"><CampoData required value={form.inicio} onChange={(e) => setForm({ ...form, inicio: e.target.value })} /></Campo>
          <Campo rotulo="Dias *" dica="Falta sem justificativa: 15 dias">
            <input className="campo tabular" required type="number" min={1} max={3650} value={form.dias} onChange={(e) => setForm({ ...form, dias: e.target.value })} />
          </Campo>
        </form>
      )}
    </Modal>
  );
}

export default function Policiais() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const unidades = useUnidades();
  const [filtro, setFiltro] = useState({ busca: '', plantao: '', unidadeId: '', somenteBloqueados: false });
  const [pagina, setPagina] = useState(1);
  const { dados, carregando, erro, recarregar } = useDados('/api/policiais', { ...filtro, page: pagina, pageSize: 50 });
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');
  const [bloqueando, setBloqueando] = useState(null);
  const [extrato, setExtrato] = useState(null);
  const [incluindo, setIncluindo] = useState(false);
  const incluir = async (s) => {
    setIncluindo(false);
    setErroForm('');
    setForm({ id: s.id, nome: s.nome, matricula: s.matricula, unidade: s.unidade, plantao: '', servicoOrdinario: false, telefone: '', observacao: '',
      bloqueios: [], naCarteira: false, dataNascimento: '', novo: true });
  };
  const set = (k) => (e) => { setFiltro({ ...filtro, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value }); setPagina(1); };

  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.put(`/api/policiais/${form.id}`, { plantao: form.plantao || null, servicoOrdinario: form.servicoOrdinario, telefone: form.telefone, observacao: form.observacao,
      dataNascimento: form.naCarteira ? null : form.dataNascimento || null });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  const editar = async (p) => {
    setErroForm('');
    const [r, a] = await Promise.all([api.get(`/api/policiais/${p.id}`), api.get(`/api/policiais/${p.id}/acesso`)]);
    if (r.success) setForm({ ...r.data, plantao: r.data.plantao || '', telefone: r.data.telefone || '', observacao: r.data.observacao || '', acesso: a.data });
  };
  const salvarAcesso = async (mudanca) => {
    const novo = { ...form.acesso, ...mudanca };
    const r = await api.put(`/api/policiais/${form.id}/acesso`, { perfil: novo.perfil, unidadeId: novo.unidadeId ? Number(novo.unidadeId) : null, ativo: novo.situacao !== 'SUSPENSO' });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    const a = await api.get(`/api/policiais/${form.id}/acesso`);
    setForm({ ...form, acesso: a.data });
  };
  const redefinir = async () => {
    if (!window.confirm('Apagar a senha do policial? Ele terá de refazer o primeiro acesso (CPF, matrícula e nascimento).')) return;
    const r = await api.post(`/api/policiais/${form.id}/acesso/redefinir`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    const a = await api.get(`/api/policiais/${form.id}/acesso`);
    setForm({ ...form, acesso: a.data });
  };

  return (
    <>
      <CabecalhoPagina titulo="Policiais penais"
        subtitulo="Policiais da Carteira Funcional e os incluídos pela Central. Aqui ficam os dados do PJES: plantão (define as folgas), serviço ordinário da Central, bloqueios e acesso ao portal."
        acoes={opera && <button type="button" className="btn-secundario" onClick={() => setIncluindo(true)}><Icone nome="person_add" /> Incluir servidor fora da Carteira</button>} />
      <div className="cartao p-4 mb-4 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 items-end">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Policial</span>
          <input className="campo" value={filtro.busca} onChange={set('busca')} placeholder="Nome, matrícula ou CPF" /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Plantão</span>
          <select className="campo" value={filtro.plantao} onChange={set('plantao')}>
            <option value="">Todos</option>{PLANTOES.map((p) => <option key={p.valor} value={p.valor}>{p.rotulo}</option>)}<option value="SEM">Sem plantão informado</option>
          </select></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Lotação</span>
          <select className="campo" value={filtro.unidadeId} onChange={set('unidadeId')}>
            <option value="">Todas</option>{unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
          </select></label>
        <label className="inline-flex items-center gap-2 pb-2"><input type="checkbox" checked={filtro.somenteBloqueados} onChange={set('somenteBloqueados')} /> Só bloqueados hoje</label>
      </div>

      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="badge" texto="Nenhum policial encontrado." /> : (
          <>
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Nome</th><th>Matrícula</th><th>CPF</th><th>Lotação</th><th>Plantão</th><th>Situação</th>{opera && <th />}</tr></thead>
                <tbody>
                  {dados.items.map((p) => (
                    <tr key={p.id}>
                      <td className="font-semibold">{p.nome}{p.servicoOrdinario && <span className="ml-2"><Selo cor="azul">Serviço ordinário</Selo></span>}</td>
                      <td className="tabular whitespace-nowrap">{p.matricula || '—'}</td>
                      <td className="tabular whitespace-nowrap">{fmtCpf(p.cpf)}</td>
                      <td>{p.unidade || '—'}</td>
                      <td className="whitespace-nowrap">{rotuloPlantao(p.plantao)}</td>
                      <td>{p.bloqueadoAte ? <Selo cor="vermelho">Bloqueado até {fmtData(p.bloqueadoAte)}</Selo> : <Selo cor="verde">Liberado</Selo>}</td>
                      {opera && (
                        <td className="text-right whitespace-nowrap">
                          <button type="button" className="btn-icone" aria-label={`Editar ${p.nome}`} title="Plantão e dados do PJES" onClick={() => editar(p)}><Icone nome="edit" /></button>
                          <button type="button" className="btn-icone hover:!text-error" aria-label={`Bloquear ${p.nome}`} title="Bloquear" onClick={() => setBloqueando(p)}><Icone nome="block" /></button>
                          <button type="button" className="btn-icone" aria-label={`Escalas de ${p.nome}`} title="Escalas no período (extrato)" onClick={() => setExtrato({ p, de: inicioMesIso(), ate: fimMesIso() })}><Icone nome="fact_check" /></button>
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

      <Modal aberto={incluindo} titulo="Incluir servidor no PJES" onFechar={() => setIncluindo(false)}>
        <div className="flex flex-col gap-form-element-gap">
          <Alerta tipo="info">Para policiais que trabalham no PJES mas não estão no cadastro da Carteira Funcional. Depois de incluído, ele aparece na lista, pode lançar datas e ser escalado.</Alerta>
          <Campo rotulo="Servidor">
            <AutoComplete id="servidor-fora" valor={null} onSelecionar={incluir} buscar={buscarPolicial('/api/policiais/servidores')}
              placeholder="Nome, matrícula ou CPF" rotuloSelecionado={(x) => x.nome}
              renderItem={(x) => <div><div className="font-semibold">{x.nome}</div><div className="font-label-md text-label-md text-on-surface-variant">{x.matricula ? `Mat. ${x.matricula}` : ''}{x.cpf ? ` · CPF ${fmtCpf(x.cpf)}` : ' · sem CPF'}{x.unidade ? ` · ${x.unidade}` : ''}</div></div>} />
          </Campo>
        </div>
      </Modal>

      <Modal aberto={!!form} titulo={form?.novo ? 'Incluir no PJES' : 'Policial no PJES'} onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button>
          <button type="submit" form="form-policial" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-policial" onSubmit={salvar} className="grid grid-cols-2 gap-form-element-gap">
            <p className="col-span-2 font-body-md text-body-md"><strong>{form.nome}</strong>{form.matricula ? ` · Mat. ${form.matricula}` : ''}{form.unidade ? ` · ${form.unidade}` : ''}</p>
            <Alerta className="col-span-2">{erroForm}</Alerta>
            <Campo rotulo="Plantão">
              <select className="campo" value={form.plantao} onChange={(e) => setForm({ ...form, plantao: e.target.value })}>
                <option value="">Não informado</option>{PLANTOES.map((p) => <option key={p.valor} value={p.valor}>{p.rotulo}</option>)}
              </select>
            </Campo>
            {!form.naCarteira && (
              <Campo rotulo="Data de nascimento" dica="Usada no primeiro acesso ao portal (o servidor não está na Carteira)">
                <CampoData value={form.dataNascimento || ''} onChange={(e) => setForm({ ...form, dataNascimento: e.target.value })} />
              </Campo>
            )}
            <Campo rotulo="Telefone para a escala"><input className="campo" maxLength={20} value={form.telefone} onChange={(e) => setForm({ ...form, telefone: e.target.value })} placeholder={form.celular || ''} /></Campo>
            <label className="col-span-2 inline-flex items-start gap-2">
              <input type="checkbox" className="mt-1" checked={form.servicoOrdinario} onChange={(e) => setForm({ ...form, servicoOrdinario: e.target.checked })} />
              <span>Serviço ordinário na Central (lotado na Central, trabalha nos hospitais pela escala, mas <strong>não entra no pagamento de PJES</strong>)</span>
            </label>
            <Campo rotulo="Observação" className="col-span-2"><input className="campo" maxLength={500} value={form.observacao} onChange={(e) => setForm({ ...form, observacao: e.target.value })} /></Campo>
            {form.acesso && !form.novo && (
              <div className="col-span-2 rounded-lg border border-outline-variant p-3 flex flex-col gap-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <p className="rotulo">Acesso ao portal do PJES</p>
                  <Selo cor={form.acesso.situacao === 'ATIVO' ? 'verde' : form.acesso.situacao === 'SUSPENSO' ? 'vermelho' : 'amarelo'}>
                    {form.acesso.situacao === 'ATIVO' ? `Ativo${form.acesso.ultimoAcessoEm ? ' · último acesso ' + new Date(form.acesso.ultimoAcessoEm).toLocaleDateString('pt-BR') : ''}` : form.acesso.situacao === 'SUSPENSO' ? 'Suspenso' : 'Aguardando primeiro acesso'}
                  </Selo>
                </div>
                {opera && (
                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 items-end">
                    <Campo rotulo="Perfil no portal">
                      <select className="campo" value={form.acesso.perfil} onChange={(e) => salvarAcesso({ perfil: e.target.value, unidadeId: e.target.value === 'SUPERVISOR' ? form.acesso.unidadeId : null })}>
                        <option value="POLICIAL">Policial</option><option value="SUPERVISOR">Supervisor (lança reforços)</option>
                      </select>
                    </Campo>
                    {form.acesso.perfil === 'SUPERVISOR' && (
                      <Campo rotulo="Unidade do supervisor">
                        <select className="campo" value={form.acesso.unidadeId || ''} onChange={(e) => salvarAcesso({ unidadeId: e.target.value })}>
                          <option value="">Lotação do policial</option>{unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
                        </select>
                      </Campo>
                    )}
                    <div className="sm:col-span-2 flex flex-wrap gap-2">
                      {form.acesso.situacao === 'ATIVO' && <button type="button" className="btn-secundario" onClick={redefinir}><Icone nome="lock_reset" /> Redefinir senha</button>}
                      <button type="button" className="btn-secundario" onClick={() => salvarAcesso({ situacao: form.acesso.situacao === 'SUSPENSO' ? 'ATIVO' : 'SUSPENSO' })}>
                        <Icone nome={form.acesso.situacao === 'SUSPENSO' ? 'person_check' : 'person_off'} /> {form.acesso.situacao === 'SUSPENSO' ? 'Reativar acesso' : 'Suspender acesso'}
                      </button>
                    </div>
                  </div>
                )}
              </div>
            )}
            {form.bloqueios.length > 0 && (
              <div className="col-span-2">
                <p className="rotulo mb-2">Histórico de bloqueios</p>
                <ul className="flex flex-col gap-1.5 max-h-48 overflow-y-auto">
                  {form.bloqueios.map((b) => (
                    <li key={b.id} className="font-body-md text-body-md">
                      {fmtData(b.inicio)} a {fmtData(b.fim)} ({b.dias} dias) · {b.motivo}
                      {b.liberadoEm ? <span className="text-on-surface-variant"> · liberado: {b.motivoLiberacao}</span> : b.vigente ? <span className="ml-1"><Selo cor="vermelho">Vigente</Selo></span> : null}
                    </li>
                  ))}
                </ul>
              </div>
            )}
          </form>
        )}
      </Modal>
      <NovoBloqueio policial={bloqueando} onFechar={() => setBloqueando(null)} onSalvo={recarregar} />
      {extrato && <Extrato extrato={extrato} onMudar={setExtrato} onFechar={() => setExtrato(null)} />}
    </>
  );
}

function Extrato({ extrato, onMudar, onFechar }) {
  const { dados, carregando } = useDados(`/api/escala/policial/${extrato.p.id}`, { de: extrato.de, ate: extrato.ate });
  const realizadas = (dados || []).filter((e) => e.situacao === 'ESCALADO').length;
  return (
    <Modal aberto titulo={`Escalas · ${extrato.p.nome}`} onFechar={onFechar} largura="max-w-3xl">
      <div className="grid grid-cols-2 gap-3 mb-3">
        <Campo rotulo="De"><CampoData value={extrato.de} onChange={(e) => e.target.value && onMudar({ ...extrato, de: e.target.value })} /></Campo>
        <Campo rotulo="Até"><CampoData value={extrato.ate} min={extrato.de} onChange={(e) => e.target.value && onMudar({ ...extrato, ate: e.target.value })} /></Campo>
      </div>
      {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="fact_check" texto="Nenhuma escala no período." /> : (
        <>
          <p className="font-body-md text-body-md mb-2"><strong>{realizadas}</strong> PJES no período</p>
          <table className="tabela">
            <thead><tr><th>Data</th><th>Turno</th><th>Evento</th><th>Situação</th></tr></thead>
            <tbody>{dados.map((e) => (
              <tr key={e.id}><td className="tabular">{fmtData(e.data)}</td><td>{rotuloTurno(e.turno)}</td><td>{descreverEvento(e)}</td><td><SeloEscala item={e} />{e.emergencial && <span className="ml-1"><Selo cor="vermelho">Emergencial</Selo></span>}</td></tr>
            ))}</tbody>
          </table>
        </>
      )}
    </Modal>
  );
}
