import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import { SeletorMunicipio } from '@seap/components/ui/Seletores';
import { useDados } from '@seap/lib/useDados';

const TIPOS = { HOSPITAL: 'Hospital', FORUM: 'Fórum', UNIDADE: 'Unidade (legado)' };
const vazio = { tipo: 'HOSPITAL', sigla: '', nome: '', regiaoId: '', municipio: null, interior: false, ativo: true };

function separarMunicipio(texto, id) {
  if (!texto) return null;
  const i = texto.lastIndexOf('/');
  return { id, nome: texto.slice(0, i), uf: texto.slice(i + 1) };
}

// Hospitais (custódias) e fóruns (apresentações).
export default function Locais() {
  const admin = usePerfil() === 'ADMIN';
  const avisar = useAviso();
  const [tipo, setTipo] = useState('');
  const [busca, setBusca] = useState('');
  const { dados, carregando, erro, recarregar } = useDados('/api/cadastros/locais', { tipo, busca });
  const regioes = useDados('/api/cadastros/regioes').dados || [];
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');

  const salvar = async (e) => {
    e.preventDefault();
    const corpo = { tipo: form.tipo, sigla: form.sigla, nome: form.nome, regiaoId: form.regiaoId ? Number(form.regiaoId) : null,
      municipioId: form.municipio?.id ?? null, interior: form.interior, ativo: form.ativo };
    const r = form.id ? await api.put(`/api/cadastros/locais/${form.id}`, corpo) : await api.post('/api/cadastros/locais', corpo);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  const excluir = async (x) => {
    if (!window.confirm(`Excluir "${x.nome}"?`)) return;
    const r = await api.del(`/api/cadastros/locais/${x.id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) recarregar();
  };

  const editar = (x) => { setErroForm(''); setForm({ ...x, sigla: x.sigla || '', regiaoId: x.regiaoId || '', municipio: separarMunicipio(x.municipio, x.municipioId) }); };

  return (
    <>
      <CabecalhoPagina titulo="Hospitais e fóruns" subtitulo="Locais dos eventos: hospitais das custódias e fóruns das apresentações. Os marcados “a confirmar” vieram do sistema antigo com nome provisório: corrija o nome e a sigla aqui."
        acoes={admin && <button type="button" className="btn-primario" onClick={() => { setErroForm(''); setForm({ ...vazio }); }}><Icone nome="add" /> Novo local</button>} />
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        <div className="p-4 border-b border-outline-variant/60 flex flex-wrap gap-3">
          <select className="campo !w-44" value={tipo} onChange={(e) => setTipo(e.target.value)} aria-label="Tipo de local">
            <option value="">Todos os tipos</option>{Object.entries(TIPOS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
          <input className="campo sm:!w-80" placeholder="Buscar por sigla ou nome" value={busca} onChange={(e) => setBusca(e.target.value)} aria-label="Buscar local" />
        </div>
        {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="local_hospital" texto="Nenhum local encontrado." /> : (
          <div className="overflow-x-auto">
            <table className="tabela">
              <thead><tr><th>Tipo</th><th>Sigla</th><th>Nome</th><th>Região</th><th>Município</th><th>Situação</th>{admin && <th />}</tr></thead>
              <tbody>
                {dados.map((x) => (
                  <tr key={x.id}>
                    <td>{TIPOS[x.tipo]}</td>
                    <td className="font-semibold whitespace-nowrap">{x.sigla || '—'}</td>
                    <td>{x.nome}{x.interior && <span className="ml-2"><Selo>Interior</Selo></span>}</td>
                    <td>{x.regiao || '—'}</td>
                    <td>{x.municipio || '—'}</td>
                    <td>{x.ativo ? <Selo cor="verde">Ativo</Selo> : <Selo>Inativo</Selo>}</td>
                    {admin && (
                      <td className="text-right whitespace-nowrap">
                        <button type="button" className="btn-icone" aria-label={`Editar ${x.nome}`} onClick={() => editar(x)}><Icone nome="edit" /></button>
                        <button type="button" className="btn-icone hover:!text-error" onClick={() => excluir(x)} aria-label={`Excluir ${x.nome}`}><Icone nome="delete" /></button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Modal aberto={!!form} titulo={form?.id ? 'Editar local' : 'Novo local'} onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button>
          <button type="submit" form="form-local" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-local" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-3 gap-form-element-gap">
            <Alerta className="sm:col-span-3">{erroForm}</Alerta>
            <Campo rotulo="Tipo *">
              <select className="campo" value={form.tipo} onChange={(e) => setForm({ ...form, tipo: e.target.value })}>
                {Object.entries(TIPOS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
              </select>
            </Campo>
            <Campo rotulo="Sigla"><input className="campo uppercase" maxLength={30} value={form.sigla} onChange={(e) => setForm({ ...form, sigla: e.target.value })} placeholder="Ex.: HR" /></Campo>
            <Campo rotulo="Região">
              <select className="campo" value={form.regiaoId} onChange={(e) => setForm({ ...form, regiaoId: e.target.value })}>
                <option value="">Sem região</option>{regioes.map((r) => <option key={r.id} value={r.id}>{r.nome}</option>)}
              </select>
            </Campo>
            <Campo rotulo="Nome *" className="sm:col-span-3"><input className="campo" required maxLength={200} value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })} placeholder="Ex.: Hospital da Restauração" /></Campo>
            <Campo rotulo="Município" className="sm:col-span-2"><SeletorMunicipio valor={form.municipio} onSelecionar={(m) => setForm({ ...form, municipio: m })} /></Campo>
            <div className="flex flex-col justify-end gap-2 pb-1">
              <label className="inline-flex items-center gap-2"><input type="checkbox" checked={form.interior} onChange={(e) => setForm({ ...form, interior: e.target.checked })} /> Interior</label>
              <label className="inline-flex items-center gap-2"><input type="checkbox" checked={form.ativo} onChange={(e) => setForm({ ...form, ativo: e.target.checked })} /> Ativo</label>
            </div>
          </form>
        )}
      </Modal>
    </>
  );
}
