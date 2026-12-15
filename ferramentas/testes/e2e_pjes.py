"""Teste ponta a ponta da API do PJES (mesmo banco de teste das Diárias: database/dev/*.sql).
Uso: python3 ferramentas/testes/e2e_pjes.py [http://localhost:5245]
Rode depois do e2e_api.py das Diárias no mesmo banco: ele sincroniza os policiais da Carteira para comum.servidor."""
import json, sys, time, urllib.request, urllib.error
B = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5245"
def call(m, p, body=None, tok=None):
    r = urllib.request.Request(B + p, method=m, data=json.dumps(body).encode() if body is not None else None,
        headers={"Content-Type": "application/json", **({"Authorization": "Bearer " + tok} if tok else {})})
    t0 = time.time()
    try:
        with urllib.request.urlopen(r, timeout=120) as x: return x.status, json.loads(x.read() or b'null')
    except urllib.error.HTTPError as e:
        try: return e.code, json.loads(e.read())
        except Exception: return e.code, {"success": False, "message": f"HTTP {e.code} sem corpo JSON"}
    finally:
        if time.time() - t0 > 3: print(f"LENTO {time.time() - t0:.1f}s {m} {p}")
falhas = 0
def ok(n, c, x=""):
    global falhas
    if not c: falhas += 1
    print(("PASS " if c else "FAIL ") + n, x)

s,r=call("GET","/api/saude"); ok("saude", s==200 and r["sistema"]=="PJES SEAP")
s,r=call("POST","/api/auth/login",{"cpf":"10433218100","senha":"123456"}); ok("login admin geral no PJES", s==200 and r["data"]["perfil"]=="ADMIN", str(s)); T=r["data"]["token"]
s,r=call("POST","/api/auth/login",{"cpf":"96001338914","senha":"123456"}); ok("usuario sem perfil no PJES bloqueado", s==401 and "PJES" in r["message"])
s,r=call("GET","/api/cadastros/regioes",tok=T); ok("regioes iniciais", len(r["data"])==6 and any(x["nome"]=="Recife" for x in r["data"]), str(len(r["data"])))
rec=[x for x in r["data"] if x["nome"]=="Recife"][0]["id"]
s,r=call("GET","/api/cadastros/locais?tipo=FORUM",tok=T); ok("foruns iniciais", len(r["data"])==2)
s,m=call("GET","/api/localidades/municipios?busca=recife",tok=T); mun=m["data"][0]["id"]; ok("municipios (compartilhado)", s==200)
s,r=call("POST","/api/cadastros/locais",{"tipo":"HOSPITAL","sigla":"hr","nome":"Hospital da Restauração","regiaoId":rec,"municipioId":mun,"interior":False,"ativo":True},tok=T); ok("cria hospital", r["success"], r.get("message")); hid=r["data"]
s,r=call("POST","/api/cadastros/locais",{"tipo":"HOSPITAL","sigla":"","nome":"hospital da restauração","regiaoId":None,"municipioId":None,"interior":False,"ativo":True},tok=T); ok("nome duplicado recusado", s==400)
s,r=call("GET","/api/cadastros/locais?busca=restaura",tok=T); x=r["data"][0]; ok("busca e sigla maiuscula", x["sigla"]=="HR" and x["regiao"]=="Recife" and x["municipio"].startswith("Recife"))
s,r=call("DELETE",f"/api/cadastros/regioes/{rec}",tok=T); ok("regiao com locais nao exclui", s==400)
s,r=call("PUT",f"/api/cadastros/locais/{hid}",{"tipo":"HOSPITAL","sigla":"HR","nome":"Hospital da Restauração","regiaoId":rec,"municipioId":mun,"interior":False,"ativo":False},tok=T); ok("desativa hospital", r["success"])
s,r=call("GET","/api/relatorios/auditoria?entidade=local",tok=T); ok("auditoria do PJES", any(a["entidade"]=="local" and a["acao"]=="ALTERACAO" for a in r["data"]["items"]))
s,r=call("GET","/api/relatorios/auditoria?entidade=local"); ok("auditoria exige login", s==401)
s,r=call("GET","/api/usuarios?somenteComAcesso=false",tok=T); ok("usuarios (compartilhado)", s==200 and r["data"]["totalItems"]>0)
s,r=call("POST","/api/usuarios",{"nome":"Operador Central","cpf":"529.982.247-25","matricula":"1","senha":"abc123","perfil":"OPERADOR"},tok=T); oid=r.get("data"); ok("cria operador no PJES", r["success"], r.get("message"))
s,r=call("POST","/api/auth/login",{"cpf":"52998224725","senha":"abc123"}); ok("operador entra no PJES", s==200 and r["data"]["perfil"]=="OPERADOR"); TO=r["data"]["token"]
s,r=call("POST","/api/cadastros/regioes",{"nome":"X","ativo":True},tok=TO); ok("operador nao gere cadastros", s==403, str(s))
# ======================= Entrega 1: policiais, bloqueios, detentos e custódias =======================
import datetime as D
hoje=D.date.today(); iso=lambda d: d.isoformat(); ontem=hoje-D.timedelta(days=1); suf=str(D.datetime.now().microsecond)
s,r=call("GET","/api/policiais?pageSize=50",tok=T); pol=r["data"]["items"]; ok("lista policiais (servidores da Carteira)", len(pol)>0, str(r["data"]["totalItems"]))
p1=pol[0]["id"]
s,r=call("GET","/api/policiais/buscar?termo="+pol[0]["nome"].split()[0],tok=T); ok("busca policial", any(x["id"]==p1 for x in r["data"]))
s,r=call("PUT",f"/api/policiais/{p1}",{"plantao":"b","servicoOrdinario":True,"telefone":"81 99999-0000","observacao":None},tok=T); ok("define plantao e servico ordinario", r["success"], r.get("message"))
s,r=call("PUT",f"/api/policiais/{p1}",{"plantao":"Z","servicoOrdinario":False,"telefone":None,"observacao":None},tok=T); ok("plantao invalido recusado", s==400)
s,r=call("GET","/api/policiais?plantao=B",tok=T); ok("filtro por plantao", any(x["id"]==p1 and x["plantao"]=="B" and x["servicoOrdinario"] for x in r["data"]["items"]))
s,r=call("POST","/api/policiais/bloqueios",{"servidorId":p1,"motivo":"Faltou à custódia sem justificativa","inicio":iso(ontem),"dias":15},tok=T); bid=r["data"]; ok("bloqueia 15 dias", r["success"], r.get("message"))
s,r=call("GET",f"/api/policiais/{p1}",tok=T); x=r["data"]; ok("bloqueado ate inicio+14", x["bloqueadoAte"]==iso(ontem+D.timedelta(days=14)) and x["bloqueios"][0]["dias"]==15, str(x["bloqueadoAte"]))
s,r=call("GET","/api/policiais?somenteBloqueados=true",tok=T); ok("filtro de bloqueados", any(y["id"]==p1 for y in r["data"]["items"]))
s,r=call("GET","/api/policiais/buscar?termo="+pol[0]["nome"].split()[0],tok=T); ok("busca mostra bloqueado", any(y["id"]==p1 and y["bloqueado"] for y in r["data"]))
s,r=call("POST",f"/api/policiais/bloqueios/{bid}/liberacao",{"motivo":""},tok=T); ok("liberar exige motivo", s==400)
s,r=call("POST",f"/api/policiais/bloqueios/{bid}/liberacao",{"motivo":"Apresentou atestado"},tok=T); ok("libera bloqueio", r["success"])
s,r=call("GET","/api/policiais/bloqueios?somenteVigentes=false&busca="+pol[0]["nome"].split()[0],tok=T); b=[y for y in r["data"]["items"] if y["id"]==bid][0]
ok("bloqueio liberado continua no historico", b["liberadoEm"] and b["motivoLiberacao"]=="Apresentou atestado" and not b["vigente"])
s,r=call("POST","/api/policiais/bloqueios",{"servidorId":p1,"motivo":"x","inicio":iso(hoje),"dias":0},tok=T); ok("dias invalidos recusados", s==400)

s,r=call("POST","/api/cadastros/locais",{"tipo":"HOSPITAL","sigla":"HGV","nome":"Hospital Getúlio Vargas E2E "+suf,"regiaoId":rec,"municipioId":mun,"interior":False,"ativo":True},tok=T); h1=r["data"]
s,r=call("POST","/api/cadastros/locais",{"tipo":"HOSPITAL","sigla":"HRA","nome":"Hospital Regional do Agreste E2E "+suf,"regiaoId":None,"municipioId":None,"interior":True,"ativo":True},tok=T); h2=r["data"]
s,r=call("GET","/api/cadastros/locais?tipo=FORUM",tok=T); forum=r["data"][0]["id"]
pront="99"+suf
s,r=call("GET",f"/api/detentos/prontuario/{pront}",tok=T); ok("prontuario inexistente devolve nulo", s==200 and r["data"] is None)
s,r=call("POST","/api/custodias",{"prontuario":pront,"nome":None,"unidadeId":None,"localId":h1,"setor":"Urgência","dataEntrada":iso(ontem),"interior":None,"observacao":None},tok=T); ok("sem nome nao cadastra detento novo", s==400, r.get("message"))
s,r=call("POST","/api/custodias",{"prontuario":pront,"nome":"jose da silva e2e","unidadeId":None,"localId":forum,"setor":None,"dataEntrada":iso(ontem),"interior":None,"observacao":None},tok=T); ok("forum nao serve para custodia", s==400)
s,r=call("POST","/api/custodias",{"prontuario":pront,"nome":"jose da silva e2e","unidadeId":None,"localId":h1,"setor":"Urgência","dataEntrada":iso(hoje+D.timedelta(days=1)),"interior":None,"observacao":None},tok=T); ok("entrada futura recusada", s==400)
s,r=call("POST","/api/custodias",{"prontuario":"0"+pront,"nome":"jose da silva e2e","unidadeId":None,"localId":h1,"setor":"Urgência","dataEntrada":iso(ontem),"interior":None,"observacao":"PPL de alta periculosidade"},tok=T); cid=r["data"]; ok("interna e cadastra detento", r["success"], r.get("message"))
s,r=call("GET",f"/api/detentos/prontuario/{pront}",tok=T); ok("detento com prontuario sem zeros e nome maiusculo", r["data"]["nome"]=="JOSE DA SILVA E2E" and r["data"]["custodiaAtivaId"]==cid)
s,r=call("POST","/api/custodias",{"prontuario":pront,"nome":None,"unidadeId":None,"localId":h2,"setor":None,"dataEntrada":iso(hoje),"interior":None,"observacao":None},tok=T); ok("nao interna duas vezes", s==400, r.get("message"))
s,r=call("GET","/api/custodias?busca="+pront,tok=T); c=r["data"]["items"][0]; ok("lista internados", c["id"]==cid and c["situacao"]=="INTERNADO" and c["dias"]==2 and c["localSigla"]=="HGV" and c["regiao"]=="Recife", str(c))
s,r=call("PUT",f"/api/custodias/{cid}/setor",{"setor":"7º andar, Enf 711"},tok=T); ok("informa setor", r["success"])
s,r=call("POST",f"/api/custodias/{cid}/transferencia",{"data":iso(hoje),"localId":h1,"setor":None},tok=T); ok("transferir para o mesmo hospital recusado", s==400)
s,r=call("POST",f"/api/custodias/{cid}/transferencia",{"data":iso(hoje),"localId":h2,"setor":"UTI"},tok=T); ok("transfere de hospital", r["success"])
s,r=call("GET",f"/api/custodias/{cid}",tok=T); c=r["data"]["custodia"]; ev=[e["tipo"] for e in r["data"]["eventos"]]
ok("transferencia muda hospital, setor e custodiante", c["localId"]==h2 and c["setor"]=="UTI" and c["interior"], str(c))
ok("linha do tempo completa", ev==["INTERNACAO","SETOR","TRANSFERENCIA"], str(ev))
s,r=call("GET","/api/custodias/resumo",tok=T); ok("resumo do painel", r["data"]["internados"]>=1 and r["data"]["interior"]>=1)
s,r=call("POST",f"/api/custodias/{cid}/saida",{"situacao":"ALTA","data":iso(ontem-D.timedelta(days=3)),"observacao":None},tok=T); ok("saida antes da entrada recusada", s==400)
s,r=call("POST",f"/api/custodias/{cid}/saida",{"situacao":"FUGA","data":iso(hoje),"observacao":None},tok=T); ok("situacao invalida recusada", s==400)
s,r=call("POST",f"/api/custodias/{cid}/saida",{"situacao":"ALTA","data":iso(hoje),"observacao":"Resgate pela PRRL"},tok=T); ok("registra alta", r["success"])
s,r=call("GET","/api/custodias?busca="+pront,tok=T); ok("alta sai dos internados", r["data"]["totalItems"]==0)
s,r=call("GET",f"/api/custodias?situacao=ENCERRADAS&de={iso(hoje)}&ate={iso(hoje)}&busca={pront}",tok=T); ok("encerradas por periodo da saida", r["data"]["totalItems"]==1 and r["data"]["items"][0]["situacao"]=="ALTA")
s,r=call("PUT",f"/api/custodias/{cid}/setor",{"setor":"x"},tok=T); ok("encerrada nao muda setor", s==400)
s,r=call("PUT",f"/api/custodias/{cid}/correcao",{"dataEntrada":iso(ontem-D.timedelta(days=1)),"dataSaida":iso(hoje),"interior":True,"motivo":"Data de entrada lançada errada"},tok=T); ok("corrige data de entrada", r["success"], r.get("message"))
s,r=call("POST",f"/api/custodias/{cid}/reabertura",{"motivo":""},tok=T); ok("reabrir exige motivo", s==400)
s,r=call("POST",f"/api/custodias/{cid}/reabertura",{"motivo":"Alta lançada no preso errado"},tok=T); ok("reabre custodia", r["success"])
s,r=call("GET",f"/api/custodias/{cid}",tok=T); c=r["data"]["custodia"]; ev=[e["tipo"] for e in r["data"]["eventos"]]
ok("reaberta volta a internado e mantem historico", c["situacao"]=="INTERNADO" and c["dataSaida"] is None and ev[-3:]==["SAIDA","CORRECAO","REABERTURA"], str(ev))
s,r=call("DELETE",f"/api/custodias/{cid}",tok=T); ok("custodia com movimentacao nao exclui", s==400)
s,r=call("POST",f"/api/custodias/{cid}/saida",{"situacao":"OBITO","data":iso(hoje),"observacao":None},tok=T)
s,r=call("POST","/api/custodias",{"prontuario":pront,"nome":None,"unidadeId":None,"localId":h1,"setor":None,"dataEntrada":iso(hoje),"interior":None,"observacao":None},tok=T); c2=r["data"]; ok("nova internacao do mesmo detento apos a saida", r["success"], r.get("message"))
s,r=call("GET",f"/api/custodias/{c2}",tok=T); ok("historico de internacoes anteriores", len(r["data"]["outrasInternacoes"])==1 and r["data"]["outrasInternacoes"][0]["situacao"]=="OBITO")
s,r=call("POST",f"/api/custodias/{cid}/reabertura",{"motivo":"teste"},tok=T); ok("nao reabre com outra internacao ativa", s==400)
s,r=call("DELETE",f"/api/custodias/{c2}",tok=TO); ok("operador nao exclui custodia", s==403)
s,r=call("DELETE",f"/api/custodias/{c2}",tok=T); ok("admin exclui lancamento sem movimentacao", r["success"])
s,r=call("GET","/api/relatorios/auditoria?entidade=custodia&pageSize=50",tok=T); ok("custodias auditadas", any(a["acao"]=="EXCLUSAO" and a["entidadeId"]==str(c2) for a in r["data"]["items"]))
s,r=call("GET",f"/api/detentos?busca={pront}",tok=T); d=r["data"]["items"][0]
s,r=call("PUT",f"/api/detentos/{d['id']}",{"prontuario":pront,"nome":"José da Silva Corrigido","unidadeId":None},tok=T); ok("edita detento", r["success"])
# ======================= Entregas 2 e 3: portal, disponibilidade, escala, vagas, ocorrências, reforços e cotas =======================
import subprocess, os
BANCO=os.environ.get("PJES_E2E_BANCO","carteira_e2e")
def sql(q): return subprocess.run(["docker","exec","diarias-postgres","psql","-U","carteira_usr","-d",BANCO,"-Atc",q],capture_output=True,text=True).stdout.strip()
amanha=hoje+D.timedelta(days=1)
s,r=call("GET","/api/policiais?pageSize=50",tok=T); pols=[x for x in r["data"]["items"] if x["cpf"]][1:6]
P=[]
for x in pols:
    nasc,mat=sql(f"select pp.data_nascimento, coalesce(s.matricula,'') from comum.servidor s join public.policia_penal pp on pp.id=s.policia_penal_id where s.id={x['id']}").split("|")
    P.append({"id":x["id"],"cpf":x["cpf"],"nasc":nasc,"mat":mat,"nome":x["nome"]})
time.sleep(61)  # limite de 10 logins/primeiros acessos por minuto
pa=lambda i,senha="Senha123",nasc=None,mat=None: call("POST","/api/portal/primeiro-acesso",{"cpf":P[i]["cpf"],"matricula":mat or P[i]["mat"],"dataNascimento":nasc or P[i]["nasc"],"novaSenha":senha})
s,r=pa(0,nasc="1970-01-01"); ok("primeiro acesso com nascimento errado recusado", s==400, r.get("message"))
s,r=pa(0,senha="fraca"); ok("senha fraca recusada", s==400)
s,r=pa(0); ok("primeiro acesso cria senha e entra", s==200 and r["data"]["perfil"]=="POLICIAL", r.get("message")); TP=[r["data"]["token"]]
s,r=pa(0); ok("primeiro acesso so uma vez", s==400)
s,r=call("POST","/api/portal/login",{"cpf":P[0]["cpf"],"senha":"errada1"}); ok("login do policial com senha errada", s==401)
s,r=call("POST","/api/portal/login",{"cpf":P[0]["cpf"],"senha":"Senha123"}); ok("login do policial", s==200 and r["data"]["perfil"]=="POLICIAL")
for i in range(1,5):
    s,r=pa(i, mat=P[i]["mat"].split("/")[0] if "/" in P[i]["mat"] else None); ok(f"primeiro acesso policial {i}", s==200, r.get("message")); TP.append(r["data"]["token"])
s,r=call("GET","/api/custodias",tok=TP[0]); ok("policial nao acessa a Central", s==403, str(s))
s,r=call("GET","/api/portal/inicio",tok=T); ok("Central nao usa o portal", s==403, str(s))
s,r=call("POST","/api/auth/senha",{"senhaAtual":"Senha123","novaSenha":"Outra456"},tok=TP[0]); ok("troca de senha da Carteira recusada para policial", s==400)

s,o=call("GET","/api/portal/opcoes",tok=TP[0]); rec_id=[x["id"] for x in o["data"]["regioes"] if x["nome"]=="Recife"][0]; f1=o["data"]["foruns"][0]["id"]
item=lambda d,t,tipo,reg=None,fo=None: {"data":iso(d),"turno":t,"tipo":tipo,"regiaoIds":reg or [],"forumIds":fo or []}
s,r=call("PUT","/api/portal/disponibilidades",{"itens":[item(hoje+D.timedelta(days=40),"DIA","CUSTODIA",[rec_id])]},tok=TP[0]); ok("data fora da janela recusada", s==400)
s,r=call("PUT","/api/portal/disponibilidades",{"itens":[item(amanha,"DIA","CUSTODIA")]},tok=TP[0]); ok("custodia sem regiao recusada", s==400)
for i in range(5):
    itens=[item(amanha,"DIA","CUSTODIA",[rec_id]), item(amanha,"NOITE","CUSTODIA",[rec_id])]
    if i==0: itens += [item(amanha,"DIA","APRESENTACAO",fo=[f1]), item(hoje,"NOITE","CUSTODIA",[rec_id])]
    s,r=call("PUT","/api/portal/disponibilidades",{"itens":itens},tok=TP[i]); ok(f"lanca datas policial {i}", r["success"], r.get("message"))
s,r=call("GET","/api/portal/disponibilidades",tok=TP[0]); ok("disponibilidades do policial", len(r["data"])==4)
s,r=call("PUT","/api/portal/disponibilidades",{"itens":[item(amanha,"DIA","CUSTODIA",[rec_id]), item(amanha,"NOITE","CUSTODIA",[rec_id]), item(hoje,"NOITE","CUSTODIA",[rec_id])]},tok=TP[0])
ok("retira uma data sem perder as outras", r["data"]=={"incluidas":0,"alteradas":0,"retiradas":1}, str(r.get("data")))
s,r=call("POST","/api/policiais/bloqueios",{"servidorId":P[4]["id"],"motivo":"teste","inicio":iso(hoje),"dias":5},tok=T)

s,r=call("POST","/api/cadastros/locais",{"tipo":"HOSPITAL","sigla":"HE","nome":"Hospital Escala E2E "+suf,"regiaoId":rec,"municipioId":mun,"interior":False,"ativo":True},tok=T); he=r["data"]
s,r=call("POST","/api/custodias",{"prontuario":"77"+suf,"nome":"preso da escala","unidadeId":None,"localId":he,"setor":"UTI","dataEntrada":iso(hoje),"interior":None,"observacao":None},tok=T); ce=r["data"]
s,r=call("POST","/api/custodias",{"prontuario":"78"+suf,"nome":"outro preso","unidadeId":None,"localId":he,"setor":"UTI","dataEntrada":iso(hoje),"interior":None,"observacao":None},tok=T); ce2=r["data"]
cand=lambda **k: call("GET","/api/escala/candidatos?"+"&".join(f"{a}={b}" for a,b in {"data":iso(amanha),"turno":"DIA","tipo":"CUSTODIA","custodiaId":ce,**k}.items()),tok=T)
s,r=cand(); ids=[c["servidorId"] for c in r["data"]]
ok("candidatos: quem lançou data, sem bloqueado", set(p["id"] for p in P[:4])<=set(ids) and P[4]["id"] not in ids, str(len(ids)))
s,r=cand(incluirBloqueados="true"); b4=[c for c in r["data"] if c["servidorId"]==P[4]["id"]]; ok("candidatos com bloqueado sinalizado no fim", b4 and b4[0]["bloqueadoAte"] and r["data"][-1]["servidorId"]==P[4]["id"])
s,r=call("PUT",f"/api/policiais/{P[0]['id']}",{"plantao":"A","servicoOrdinario":False,"telefone":None,"observacao":None},tok=T)
s,r=cand(plantoes="A"); ok("filtro de plantao nos candidatos", [c["servidorId"] for c in r["data"]]==[P[0]["id"]], str([c["servidorId"] for c in r["data"]]))
esc=lambda ids,**k: call("POST","/api/escala",{"data":iso(amanha),"turno":"DIA","tipo":"CUSTODIA","custodiaId":ce,"localId":None,"servidorIds":ids,"autorizarExcedente":False,"motivo":None,**k},tok=T)
s,r=esc([P[0]["id"],P[1]["id"]]); ok("escala 2 policiais na custodia", s==200 and len(r["data"])==2, r.get("message")); e0,e1=r["data"]
s,r=esc([P[2]["id"]]); ok("terceiro policial exige autorizacao", s==400, r.get("message"))
s,r=esc([P[2]["id"]],autorizarExcedente=True); ok("excedente exige motivo", s==400)
s,r=esc([P[2]["id"]],autorizarExcedente=True,motivo="Preso de alta periculosidade"); ok("terceiro autorizado", s==200); e2=r["data"][0]
s,r=call("POST","/api/escala",{"data":iso(amanha),"turno":"DIA","tipo":"CUSTODIA","custodiaId":ce2,"localId":None,"servidorIds":[P[0]["id"]],"autorizarExcedente":False,"motivo":None},tok=T); ok("mesmo policial em dois eventos no turno recusado", s==400)
s,r=call("POST","/api/escala",{"data":iso(amanha),"turno":"DIA","tipo":"APRESENTACAO","custodiaId":None,"localId":f1,"servidorIds":[P[3]["id"]],"autorizarExcedente":False,"motivo":None},tok=T); ok("sem disponibilidade para apresentacao recusado", s==400, r.get("message"))
s,r=call("POST","/api/escala",{"data":iso(amanha),"turno":"DIA","tipo":"CUSTODIA","custodiaId":ce2,"localId":None,"servidorIds":[P[4]["id"]],"autorizarExcedente":False,"motivo":None},tok=T); ok("bloqueado nao e escalado", s==400)
s,r=call("GET",f"/api/escala/candidatos?data={iso(amanha)}&turno=NOITE&tipo=CUSTODIA&custodiaId={ce}",tok=T); rk={c["servidorId"]:c["ranking"] for c in r["data"]}
ok("ranking conta os PJES do mes", rk.get(P[0]["id"])==1 and rk.get(P[3]["id"])==0, str(rk))
s,r=call("GET",f"/api/escala/dia?data={iso(amanha)}",tok=T); ev=[c for c in r["data"]["custodias"] if c["custodiaId"]==ce][0]
ok("montagem do dia", len(ev["dia"])==3 and sum(1 for x in ev["dia"] if x["excedente"])==1 and ev["detento"]=="PRESO DA ESCALA", str(len(ev["dia"])))
s,r=call("GET",f"/api/portal/escalas?de={iso(hoje)}&ate={iso(amanha)}",tok=TP[0]); ok("policial nao ve escala antes da publicacao", r["data"]==[])
s,r=call("POST","/api/escala/publicacoes",{"data":iso(amanha),"tipos":["CUSTODIA"]},tok=T); ok("publica a escala de custodia", r["success"])
s,r=call("GET",f"/api/portal/escalas?de={iso(hoje)}&ate={iso(amanha)}",tok=TP[0]); ok("policial ve a escala publicada", len(r["data"])==1 and r["data"][0]["custodiaId"]==ce)
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1]); ok("escala publicada do dia (so custodia)", any(c["custodiaId"]==ce for c in r["data"]["custodias"]) and r["data"]["apresentacoes"]==[])
s,r=call("GET","/api/portal/inicio",tok=TP[0]); ok("inicio do policial", r["data"]["pjesNoMes"]>=1 and len(r["data"]["proximas"])==1 and r["data"]["perfil"]=="POLICIAL", str(r["data"]["pjesNoMes"]))

s,r=call("POST","/api/escala/vagas",{"data":iso(amanha),"turno":"NOITE","tipo":"CUSTODIA","custodiaId":ce,"localId":None,"quantidade":1,"autorizarExcedente":False,"motivo":None},tok=T); ok("abre vaga emergencial", r["success"]); vg=r["data"][0]
s,r=call("GET","/api/portal/vagas",tok=TP[3]); ok("vaga oculta ate ativar", not any(v["id"]==vg for v in r["data"]))
s,r=call("PUT","/api/escala/vagas/ativacao",{"data":iso(amanha),"ativa":True},tok=T); ok("ativa vagas", r["data"]>=1)
s,r=call("GET","/api/portal/vagas",tok=TP[3]); ok("policial ve a vaga", any(v["id"]==vg for v in r["data"]))
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1])  # aquece o cache da escala publicada
s,r=call("POST",f"/api/portal/vagas/{vg}/assumir",tok=TP[3]); ok("policial assume a vaga", r["success"], r.get("message"))
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1]); evp=[c for c in r["data"]["custodias"] if c["custodiaId"]==ce][0]
ok("vaga assumida aparece na hora na escala do portal (cache invalidado)", any(x["servidorId"]==P[3]["id"] for x in evp["noite"]))
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1]); ok("escala publicada servida (cache)", any(c["custodiaId"]==ce for c in r["data"]["custodias"]))
s,r=call("DELETE",f"/api/escala/publicacoes?data={iso(amanha)}&tipo=CUSTODIA",tok=T); ok("despublica a escala", r["success"], r.get("message"))
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1]); ok("despublicada some na hora do portal", r["data"]["custodias"]==[])
s,r=call("POST","/api/escala/publicacoes",{"data":iso(amanha),"tipos":["CUSTODIA"]},tok=T)
s,r=call("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[1]); ok("republicada volta na hora", any(c["custodiaId"]==ce for c in r["data"]["custodias"]))
s,r=call("POST",f"/api/portal/vagas/{vg}/assumir",tok=TP[2]); ok("vaga ja assumida", s==400)
s,r=call("GET",f"/api/escala/dia?data={iso(amanha)}",tok=T); ev=[c for c in r["data"]["custodias"] if c["custodiaId"]==ce][0]
ok("vaga assumida aparece como emergencial", any(x["servidorId"]==P[3]["id"] and x["emergencial"] for x in ev["noite"]))

s,r=call("POST",f"/api/escala/{e1}/ocorrencia",{"acao":"FALTA","novoServidorId":None,"abrirVaga":True,"motivo":"Não compareceu e não avisou"},tok=T); ok("falta com vaga no lugar", r["success"], r.get("message")); nv=r["data"]
s,r=call("GET",f"/api/policiais/{P[1]['id']}",tok=T); fb=[b for b in r["data"]["bloqueios"] if b["origem"]=="FALTA"]
ok("falta gera bloqueio automatico de 15 dias", fb and fb[0]["inicio"]==iso(amanha+D.timedelta(days=1)) and fb[0]["dias"]==15, str(fb[:1]))
s,r=call("GET",f"/api/escala/custodia/{ce}",tok=T); h={x["id"]:x for x in r["data"]}
ok("historico preserva quem faltou e liga o substituto", h[e1]["situacao"]=="FALTA" and h[nv]["substitutoDeId"]==e1 and h[nv]["emergencial"], str(len(r["data"])))
s,r=call("POST",f"/api/escala/{e0}/ocorrencia",{"acao":"SUBSTITUIR","novoServidorId":P[4]["id"],"abrirVaga":False,"motivo":"x"},tok=T); ok("substituto bloqueado recusado", s==400)
s,r=call("POST",f"/api/escala/{e0}/ocorrencia",{"acao":"SUBSTITUIR","novoServidorId":None,"abrirVaga":False,"motivo":"x"},tok=T); ok("substituir exige substituto ou vaga", s==400)
s,r=call("POST",f"/api/escala/{e1}/ocorrencia",{"acao":"CANCELAR","novoServidorId":None,"abrirVaga":False,"motivo":"x"},tok=T); ok("ocorrencia em escala ja encerrada recusada", s==400)
s,r=call("PUT","/api/portal/disponibilidades",{"itens":[item(amanha,"NOITE","CUSTODIA",[rec_id])]},tok=TP[0]); ok("nao retira data em que esta escalado", s==400, r.get("message"))
s,r=call("GET",f"/api/escala/disponibilidades?busca={P[0]['nome'].split()[0]}&de={iso(hoje)}",tok=T); ok("controle de datas da Central", any(d["escalado"] for d in r["data"]["items"]))

# setor pelo policial escalado agora
s,r=call("POST","/api/escala",{"data":iso(hoje),"turno":"NOITE","tipo":"CUSTODIA","custodiaId":ce2,"localId":None,"servidorIds":[P[0]["id"]],"autorizarExcedente":False,"motivo":None},tok=T); ok("escala o policial hoje a noite", r["success"], r.get("message"))
s,r=call("GET","/api/portal/inicio",tok=TP[0]); ok("custodia em andamento no inicio", any(c["custodiaId"]==ce2 for c in r["data"]["custodiasAgora"]))
s,r=call("PUT",f"/api/portal/custodias/{ce2}/setor",{"setor":"Enfermaria 3"},tok=TP[0]); ok("policial escalado informa o setor", r["success"])
s,r=call("PUT",f"/api/portal/custodias/{ce}/setor",{"setor":"x"},tok=TP[0]); ok("setor de outra custodia recusado", s==400)
s,r=call("GET",f"/api/custodias/{ce2}",tok=T); ok("setor do policial na linha do tempo", r["data"]["custodia"]["setor"]=="Enfermaria 3" and r["data"]["eventos"][-1]["usuarioNome"]==P[0]["nome"])

# saída da custódia dispensa a escala posterior
s,r=call("POST",f"/api/custodias/{ce}/saida",{"situacao":"ALTA","data":iso(hoje),"observacao":None},tok=T)
s,r=call("GET",f"/api/escala/custodia/{ce}",tok=T); ok("alta dispensa a escala de amanha", all(x["situacao"]!="ESCALADO" for x in r["data"]), str({x["situacao"] for x in r["data"]}))

# reforços com cota (supervisor)
time.sleep(61)  # limite de logins por minuto
s,u=call("GET","/api/localidades/unidades",tok=T); un=u["data"][0]["id"]; un2=u["data"][1]["id"]
s,r=call("PUT","/api/cotas",{"mes":iso(hoje),"unidadeId":un,"reforco":1},tok=T); ok("define cota da unidade", r["success"], r.get("message"))
s,r=call("PUT",f"/api/policiais/{P[2]['id']}/acesso",{"perfil":"SUPERVISOR","unidadeId":un,"ativo":True},tok=T); ok("Central torna o policial supervisor", r["success"])
s,r=call("POST","/api/portal/login",{"cpf":P[2]["cpf"],"senha":"Senha123"}); TS=r["data"]["token"]; ok("supervisor entra com perfil proprio", r["data"]["perfil"]=="SUPERVISOR")
ref=lambda tok,serv,unid=un,t="DIA": call("POST","/api/portal/reforcos",{"data":iso(hoje),"turno":t,"unidadeId":unid,"tipoReforco":"OUTROS","motivo":"Revista na unidade","servidorId":serv},tok=tok)
s,r=ref(TP[0],P[0]["id"]); ok("policial comum nao lanca reforco", s==403)
s,r=ref(TS,P[3]["id"],unid=un2); ok("supervisor so lanca na propria unidade", s==400)
s,r=ref(TS,P[3]["id"]); ok("supervisor lanca reforco", r["success"], r.get("message")); rf=r["data"]
s,r=ref(TS,P[0]["id"],t="DIA"); ok("cota esgotada", s==400, r.get("message"))
s,r=call("GET",f"/api/portal/reforcos?mes={iso(hoje)}",tok=TS); ok("saldo da cota no portal", r["data"]["cota"]==1 and r["data"]["usadas"]==1 and r["data"]["saldo"]==0)
s,r=call("PUT","/api/cotas",{"mes":iso(hoje),"unidadeId":un,"reforco":0},tok=T); ok("cota menor que o usado recusada", s==400)
s,r=call("POST",f"/api/portal/reforcos/{rf}/cancelamento",{"motivo":"Lançado errado"},tok=TS); ok("supervisor cancela reforco", r["success"])
s,r=call("GET",f"/api/portal/reforcos?mes={iso(hoje)}",tok=TS); ok("saldo volta depois do cancelamento", r["data"]["saldo"]==1 and r["data"]["reforcos"][0]["situacao"]=="CANCELADO")
# ajustes de 02/12/2026: supervisor sem retroativo, relatório do supervisor com data do download
ontem=hoje-D.timedelta(days=1)
s,r=call("POST","/api/portal/reforcos",{"data":iso(ontem),"turno":"DIA","unidadeId":un,"tipoReforco":"OUTROS","motivo":"Retroativo","servidorId":P[3]["id"]},tok=TS); ok("supervisor nao lanca reforco retroativo", s==400 and "hoje em diante" in r["message"], r.get("message"))
ini_mes=hoje.replace(day=1); fim_mes=(ini_mes+D.timedelta(days=32)).replace(day=1)-D.timedelta(days=1)
s,r=call("GET",f"/api/portal/reforcos/relatorio?de={iso(ini_mes)}&ate={iso(fim_mes)}",tok=TS); rr=r["data"]
ok("relatorio do supervisor no periodo", s==200 and rr["lancados"]==0 and rr["cancelados"]==1 and rr["geradoEm"] and rr["reforcos"][0]["matricula"] is not None and "Lançado errado" in rr["reforcos"][0]["motivo"], str(s))
s,r=call("GET",f"/api/portal/reforcos/relatorio?de={iso(fim_mes)}&ate={iso(ini_mes)}",tok=TS); ok("periodo invertido recusado", s==400)
s,r=call("GET",f"/api/portal/reforcos/relatorio?de={iso(ini_mes)}&ate={iso(fim_mes)}",tok=TP[0]); ok("policial comum nao ve relatorio de reforco", s==403)
rq=urllib.request.Request(B+f"/api/portal/reforcos/exportar?de={iso(ini_mes)}&ate={iso(fim_mes)}", headers={"Authorization":"Bearer "+TS})
with urllib.request.urlopen(rq, timeout=60) as x: cd=x.headers.get("Content-Disposition",""); corpo=x.read()
import io as _io, openpyxl as _ox
wr=_ox.load_workbook(_io.BytesIO(corpo)).active
ok("excel do supervisor com data do download", "Gerado em" in str(wr["A2"].value) and [c.value for c in wr[4]][:7]==["Data","Turno","Nome","Matrícula","Tipo","Motivo","Situação"] and wr["G5"].value=="Cancelado" and "_gerado_" in cd, str(wr["A2"].value))
if ontem.month==hoje.month:
    s,r=call("POST","/api/reforcos",{"data":iso(ontem),"turno":"DIA","unidadeId":un,"tipoReforco":"OUTROS","motivo":"Correção da Central","servidorId":P[3]["id"]},tok=T); ok("Central lanca reforco retroativo", r["success"], r.get("message"))
s,r=call("GET",f"/api/reforcos/relatorio?de={iso(ini_mes)}&ate={iso(fim_mes)}",tok=T); ok("relatorio da Central com todas as unidades", s==200 and r["data"]["unidade"]=="Todas as unidades" and len(r["data"]["reforcos"])>=1)
rq=urllib.request.Request(B+f"/api/reforcos/exportar?de={iso(ini_mes)}&ate={iso(fim_mes)}", headers={"Authorization":"Bearer "+T})
with urllib.request.urlopen(rq, timeout=60) as x: wc=_ox.load_workbook(_io.BytesIO(x.read())).active
ok("excel da Central com coluna de unidade", wc["C4"].value=="Unidade")
# pico das 16h: muitos policiais atrás do mesmo IP não podem ser barrados pelo limite de login
cod=[call("POST","/api/portal/login",{"cpf":P[3]["cpf"],"senha":"Senha123"})[0] for _ in range(15)]
ok("15 logins do portal no mesmo minuto e IP", all(c==200 for c in cod), str(cod))
s,r=call("PUT","/api/cotas/teto",{"mes":iso(hoje),"quantidade":5280},tok=T); ok("define teto do mes", r["success"])
s,r=call("PUT",f"/api/policiais/{P[0]['id']}",{"plantao":"A","servicoOrdinario":True,"telefone":None,"observacao":None},tok=T)
s,r=call("GET",f"/api/cotas?mes={iso(hoje)}",tok=T); m=r["data"]
ok("resumo do mes separa o servico ordinario", m["teto"]==5280 and not m["tetoPadrao"] and m["servicoOrdinario"]>=1 and m["saldo"]==m["teto"]-m["total"], str({k:m[k] for k in ["custodia","apresentacao","reforco","total","servicoOrdinario"]}))
s,r=call("POST","/api/cotas/copiar",{"de":iso(hoje),"para":iso(hoje+D.timedelta(days=32))},tok=T); ok("copia cotas para o mes seguinte", r["data"]>=1)

# gestão do acesso
s,r=call("GET",f"/api/policiais/{P[1]['id']}/acesso",tok=T); ok("situacao do acesso", r["data"]["situacao"]=="ATIVO")
s,r=call("POST",f"/api/policiais/{P[1]['id']}/acesso/redefinir",tok=T); ok("Central redefine o acesso", r["success"])
s,r=call("POST","/api/portal/login",{"cpf":P[1]["cpf"],"senha":"Senha123"}); ok("senha antiga deixa de valer", s==401)
s,r=pa(1,senha="NovaSenha9"); ok("policial refaz o primeiro acesso", s==200)
s,r=call("PUT",f"/api/policiais/{P[1]['id']}/acesso",{"perfil":"POLICIAL","unidadeId":None,"ativo":False},tok=T)
s,r=call("GET","/api/portal/inicio",tok=r and TP[1]); ok("acesso suspenso derruba a sessao", s==401, str(s))
s,r=call("POST","/api/portal/login",{"cpf":P[1]["cpf"],"senha":"NovaSenha9"}); ok("suspenso nao entra", s==401)
# ---- policial fora da Carteira: incluído pela Central, com nascimento próprio ----
sid=sql("insert into comum.servidor (nome, cpf, matricula, vinculo, ativo, origem) values ('POLICIAL SEM CARTEIRA', '11122233396', '9876543/01', 1, true, 'LEGADO') returning id").split("\n")[0]
s,r=call("GET","/api/policiais?busca=SEM%20CARTEIRA",tok=T); ok("fora da Carteira nao e policial ate ser incluido", r["data"]["totalItems"]==0)
s,r=call("GET","/api/policiais/servidores?termo=SEM%20CARTEIRA",tok=T); ok("aparece entre os servidores a incluir", any(str(x["id"])==sid for x in r["data"]))
s,r=call("PUT",f"/api/policiais/{sid}",{"plantao":"DIARISTA","servicoOrdinario":False,"telefone":None,"observacao":None,"dataNascimento":"1985-05-20"},tok=T); ok("Central inclui no PJES", r["success"], r.get("message"))
s,r=call("GET",f"/api/policiais/{sid}",tok=T); ok("incluido com nascimento e fora da Carteira", r["data"]["dataNascimento"]=="1985-05-20" and not r["data"]["naCarteira"])
s,r=call("POST","/api/portal/primeiro-acesso",{"cpf":"11122233396","matricula":"9876543","dataNascimento":"1985-05-20","novaSenha":"Senha123"}); ok("primeiro acesso de quem nao esta na Carteira", s==200, r.get("message"))
# ======================= Entrega 4: relatórios, consulta, painel, avisos, sobreaviso e fiscalização =======================
import io, openpyxl
def baixar(path, tok):
    r=urllib.request.Request(B+path, headers={"Authorization":"Bearer "+tok})
    with urllib.request.urlopen(r, timeout=120) as x: return openpyxl.load_workbook(io.BytesIO(x.read()))
s,r=call("POST","/api/fiscalizacoes",{"data":iso(hoje),"turno":"DIA","servidorId":P[3]["id"],"motivo":"HR e HGV: postos em ordem"},tok=T); ok("lanca fiscalizacao", r["success"], r.get("message"))
s,r=call("POST","/api/fiscalizacoes",{"data":iso(hoje),"turno":"DIA","servidorId":P[3]["id"],"motivo":"x"},tok=T); ok("fiscal ja escalado no turno recusado", s==400)
s,r=call("GET",f"/api/fiscalizacoes?mes={iso(hoje)}",tok=T); ok("lista fiscalizacoes do mes", any(x["servidorId"]==P[3]["id"] for x in r["data"]))
s,r=call("GET",f"/api/relatorios/painel?mes={iso(hoje)}",tok=T); pn=r["data"]
ok("painel do mes", pn["fiscalizacao"]>=1 and pn["total"]==pn["custodia"]+pn["apresentacao"]+pn["reforco"]+pn["fiscalizacao"] and pn["servicoOrdinario"]>=1 and len(pn["porDia"])>=28, str({k:pn[k] for k in ["total","custodia","reforco","fiscalizacao","servicoOrdinario"]}))
ok("painel traz a escala de amanha", pn["amanha"]["custodiaPublicada"] is True, str(pn["amanha"]))
wb=baixar(f"/api/relatorios/completo?mes={iso(hoje)}",T); ok("relatorio completo com abas", wb.sheetnames==["Pagamento","Serviço ordinário","Escalas"], str(wb.sheetnames))
pag=[row for row in wb["Pagamento"].iter_rows(min_row=5, values_only=True) if row[0] and row[0]!="Total"]
ordi=[row for row in wb["Serviço ordinário"].iter_rows(min_row=5, values_only=True) if row[0] and row[0]!="Total"]
ok("servico ordinario fora do pagamento", any(rw[0]==P[0]["nome"] for rw in ordi) and not any(rw[0]==P[0]["nome"] for rw in pag), str([rw[0] for rw in ordi]))
ok("fiscal no pagamento com a data", any(rw[0]==P[3]["nome"] and rw[7] for rw in pag), str([rw[:9] for rw in pag if rw[0]==P[3]["nome"]]))
wb=baixar(f"/api/relatorios/financeiro?mes={iso(hoje)}",T); fin=[row for row in wb["Financeiro"].iter_rows(min_row=5, values_only=True) if row[0] and row[0]!="Total"]
ok("financeiro soma igual ao painel", sum(rw[11] for rw in fin)==pn["total"], f"{sum(rw[11] for rw in fin)} x {pn['total']}")
wb=baixar(f"/api/relatorios/cotas?mes={iso(hoje)}",T); ok("relatorio de cotas", wb["Cotas"].max_row>=5)
# ======================= Fase 2 (ajustes de 02/12/2026): modalidades e valores =======================
s,r=call("GET","/api/modalidades",tok=T); mods={m["codigo"]:m for m in r["data"]}
ok("modalidades iniciais com valor de 200", set(mods)=={"CUSTODIA","APRESENTACAO","REFORCO","FISCALIZACAO"} and mods["FISCALIZACAO"]["comportamento"]=="AVULSO" and all(m["valorVigente"]==200 for m in mods.values()), str(list(mods)))
s,r=call("GET","/api/modalidades",tok=TP[3]); ok("portal le as modalidades", s==200)
s,r=call("POST","/api/modalidades",{"nome":"Escolta de visita","nomePlural":"Escoltas de visita","ativa":True,"ordem":0},tok=TO); ok("operador nao cria modalidade", s==403, str(s))
s,r=call("POST","/api/modalidades",{"nome":"Escolta de visita","nomePlural":"Escoltas de visita","ativa":True,"ordem":0},tok=T); ok("admin cria modalidade avulsa", r["success"] and r["data"]=="ESCOLTA_DE_V", str(r.get("data"))); novo=r["data"]
s,r=call("POST","/api/modalidades",{"nome":"escolta de visita","nomePlural":"x","ativa":True,"ordem":0},tok=T); ok("nome de modalidade repetido recusado", s==400)
ini_mes=hoje.replace(day=1); prox_mes=(ini_mes+D.timedelta(days=32)).replace(day=1)
s,r=call("POST","/api/modalidades/valores",{"modalidade":None,"valor":250,"vigenteDesde":iso(ini_mes-D.timedelta(days=1)),"fundamento":"x"},tok=T); ok("valor retroativo a mes fechado recusado", s==400, r.get("message"))
s,r=call("POST","/api/modalidades/valores",{"modalidade":None,"valor":250,"vigenteDesde":iso(prox_mes),"fundamento":"Decreto de teste"},tok=T); ok("valor geral futuro", r["success"], r.get("message")); vf=r["data"]
s,r=call("GET","/api/modalidades/valores",tok=T); futuro=[v for v in r["data"] if v["id"]==vf][0]; base=[v for v in r["data"] if v["vigenteDesde"]=="2021-01-01"][0]
ok("vigencias encadeadas", futuro["excluivel"] and base["vigenteAte"]==iso(prox_mes-D.timedelta(days=1)) and not base["excluivel"])
s,r=call("DELETE",f"/api/modalidades/valores/{base['id']}",tok=T); ok("valor em vigor nao e excluido", s==400)
s,r=call("DELETE",f"/api/modalidades/valores/{vf}",tok=T); ok("valor futuro excluido", r["success"])
s,r=call("POST","/api/modalidades/valores",{"modalidade":novo,"valor":300,"vigenteDesde":iso(ini_mes),"fundamento":None},tok=T); ok("valor proprio da modalidade", r["success"], r.get("message"))
s,r=call("POST","/api/fiscalizacoes",{"data":iso(hoje),"turno":"NOITE","servidorId":P[4]["id"],"motivo":"Escolta na visita do domingo","modalidade":novo},tok=T); ok("Central lanca PJES da modalidade nova", r["success"], r.get("message"))
s,r=call("GET",f"/api/fiscalizacoes?mes={iso(hoje)}&modalidade={novo}",tok=T); ok("lista filtrada pela modalidade", len(r["data"])==1 and r["data"][0]["modalidade"]=="Escolta de visita")
s,r=call("GET",f"/api/portal/escalas?de={iso(ini_mes)}&ate={iso(hoje)}",tok=TP[4]); ok("policial ve o PJES avulso no portal", any(e["tipo"]==novo for e in r["data"]), str([e["tipo"] for e in r["data"]]))
s,r=call("POST","/api/fiscalizacoes",{"data":iso(hoje),"turno":"DIA","servidorId":P[4]["id"],"motivo":"x","modalidade":"REFORCO"},tok=T); ok("modalidade com regra propria nao e lancada como avulsa", s==400)
s,r=call("PUT",f"/api/modalidades/{novo}",{"nome":"Escolta de visita","nomePlural":"Escoltas de visita","ativa":False,"ordem":5},tok=T); ok("desativa modalidade", r["success"])
s,r=call("POST","/api/fiscalizacoes",{"data":iso(hoje),"turno":"DIA","servidorId":P[4]["id"],"motivo":"x","modalidade":novo},tok=T); ok("modalidade desativada nao recebe lancamento", s==400 and "desativada" in r["message"], r.get("message"))
s,r=call("GET",f"/api/relatorios/painel?mes={iso(hoje)}",tok=T); pn2=r["data"]
ok("painel com valor pela vigencia", float(pn2["valorTotal"])==200*(pn2["total"]-1)+300 and any(m["rotulo"]=="Escoltas de visita" and m["quantidade"]==1 for m in pn2["porModalidade"]), f'{pn2["valorTotal"]} total={pn2["total"]}')
wb=baixar(f"/api/relatorios/financeiro?mes={iso(hoje)}",T); ws=wb["Financeiro"]; cab=[c.value for c in ws[4]]
fin2=[row for row in ws.iter_rows(min_row=5, values_only=True) if row[0] and row[0]!="Total"]
ok("financeiro com modalidade desativada que teve PJES e valores", "Escoltas de visita" in cab and cab[-2:]==["Valor unitário (R$)","Valor total (R$)"] and float(sum(rw[-1] for rw in fin2))==float(pn2["valorTotal"]), str(cab[-4:]))
# ======================= Fase 3: gerências, relatório gerencial, arquivo da SAD e mapa de custódias =======================
s,r=call("POST","/api/gerencias",{"nome":"Gerência Norte","sigla":"GN","ativa":True,"unidadeIds":[un]},tok=TO); ok("operador nao cadastra gerencia", s==403)
s,r=call("POST","/api/gerencias",{"nome":"Gerência Norte","sigla":"GN","ativa":True,"unidadeIds":[un,un2]},tok=T); ok("cria gerencia com unidades", r["success"], r.get("message")); g1=r["data"]
s,r=call("POST","/api/gerencias",{"nome":"Gerência Sul","sigla":"GS","ativa":True,"unidadeIds":[un]},tok=T); g2=r["data"]
s,r=call("GET","/api/gerencias",tok=T); gs={g["id"]:g for g in r["data"]}
ok("unidade fica numa gerencia so", [u["id"] for u in gs[g1]["unidades"]]==[un2] and [u["id"] for u in gs[g2]["unidades"]]==[un])
s,r=call("POST","/api/gerencias",{"nome":"gerência norte","sigla":None,"ativa":True,"unidadeIds":[]},tok=T); ok("gerencia com nome repetido recusada", s==400)
pm=f"de={iso(ini_mes)}&ate={iso(fim_mes)}"
s,r=call("GET",f"/api/relatorios/gerencial?{pm}",tok=T); gt=r["data"]
ok("gerencial geral bate com o painel", gt["total"]==pn2["total"] and float(gt["valor"])==float(pn2["valorTotal"]) and sum(g["total"] for g in gt["porUnidade"])==gt["total"], f'{gt["total"]} x {pn2["total"]}')
s,r=call("GET",f"/api/relatorios/gerencial?{pm}&modalidades={novo}",tok=T); ok("gerencial por modalidade", r["data"]["total"]==1 and float(r["data"]["valor"])==300)
s,r=call("GET",f"/api/reforcos?mes={iso(hoje)}&unidadeId={un}",tok=T); nref=sum(1 for x in r["data"] if x["situacao"]=="ESCALADO")
s,r=call("GET",f"/api/relatorios/gerencial?{pm}&modalidades=REFORCO&unidadeIds={un}",tok=T); ok("gerencial reforcos da unidade", r["data"]["total"]==nref, f'{r["data"]["total"]} x {nref}')
s,r=call("GET",f"/api/relatorios/gerencial?{pm}&modalidades=REFORCO&gerenciaIds={g2}",tok=T); ok("gerencial pela gerencia da unidade", r["data"]["total"]==nref and (nref==0 or r["data"]["porGerencia"][0]["rotulo"]=="GS"))
s,r=call("GET",f"/api/relatorios/gerencial?{pm}&detalhe=true",tok=T); ok("gerencial com detalhe", len(r["data"]["linhas"])==gt["total"] and r["data"]["geradoEm"])
s,r=call("GET",f"/api/relatorios/gerencial?de={iso(fim_mes)}&ate={iso(ini_mes)}",tok=T); ok("gerencial periodo invertido", s==400)
s,r=call("GET",f"/api/relatorios/gerencial?de={iso(hoje.replace(month=1,day=1))}&ate={iso(hoje.replace(month=12,day=31))}",tok=T); ok("gerencial do ano por mes", s==200 and any(m["rotulo"]==hoje.strftime("%Y-%m") for m in r["data"]["porMes"]))
wb=baixar(f"/api/relatorios/gerencial/exportar?{pm}",T); ok("gerencial em Excel", wb.sheetnames==["Por unidade","Por gerência","Por mês","Detalhe"] and wb["Detalhe"].max_row==4+gt["total"], str(wb.sheetnames))
wb=baixar(f"/api/relatorios/sad?mes={iso(hoje)}",T); ws=wb["tabela_final"]; sad=[r for r in ws.iter_rows(values_only=True) if r[0]]
pend=sum(r[2] for r in wb["Pendências"].iter_rows(min_row=5, values_only=True) if r[0]) if "Pendências" in wb.sheetnames else 0
ok("arquivo da SAD no layout", all(r[0]=="FREQUENCIAS" and r[6]=="PJES" and r[7]==146 and r[3]==r[4] and isinstance(r[1],int) for r in sad) and sum(r[5] for r in sad)+pend==pn2["total"], f'{sum(r[5] for r in sad)}+{pend} x {pn2["total"]}')
s,r=call("POST","/api/custodias",{"prontuario":"79"+suf,"nome":"preso da unidade","unidadeId":un,"localId":he,"setor":None,"dataEntrada":iso(hoje),"interior":None,"observacao":None,"pelaUnidade":True},tok=T); cu=r["data"]; ok("custodia acompanhada pela unidade", r["success"], r.get("message"))
s,r=call("GET","/api/custodias/mapa",tok=T); mp=r["data"]
ok("mapa separa Central e unidade", any(x["custodiaId"]==cu and x["cotas"]==0 and x["gerenciadoPor"]=="UNIDADE" for x in mp["pelaUnidade"]) and any(x["custodiaId"]==ce2 and x["cotas"]==4 for x in mp["capital"]+mp["interior"]))
s,r=call("POST","/api/escala",{"data":iso(amanha),"turno":"NOITE","tipo":"CUSTODIA","custodiaId":cu,"localId":None,"servidorIds":[P[4]["id"]],"autorizarExcedente":False,"motivo":None},tok=T); ok("custodia da unidade nao tem escala da Central", s==400 and "unidade" in r["message"], r.get("message"))
s,r=call("GET",f"/api/escala/dia?data={iso(amanha)}",tok=T); ok("custodia da unidade fora da montagem da escala", all(c["custodiaId"]!=cu for c in r["data"]["custodias"]))
s,r=call("GET",f"/api/relatorios/consulta?prontuario=78{suf}&de={iso(hoje)}&ate={iso(amanha)}",tok=T); ok("consulta por prontuario", any(x["servidorId"]==P[0]["id"] for x in r["data"]), str(len(r["data"])))
s,r=call("GET",f"/api/relatorios/consulta?de={iso(hoje)}&ate={iso(amanha)}",tok=T); ok("consulta exige prontuario ou policial", s==400)
s,r=call("GET",f"/api/relatorios/consulta?policial={P[1]['nome'].split()[0]}&de={iso(hoje)}&ate={iso(amanha)}&incluirNaoRealizadas=true",tok=T); ok("consulta por policial mostra a falta", any(x["situacao"]=="FALTA" for x in r["data"]))
s,r=call("GET","/api/relatorios/completo?mes="+iso(hoje),tok=TP[3]); ok("policial nao baixa relatorio", s==403)
s,r=call("POST","/api/avisos",{"texto":"Alta médica do PPL FULANO (prontuário 123), HR. Policiais dispensados a partir da noite."},tok=T); av=r["data"]; ok("publica aviso", r["success"])
s,r=call("GET","/api/portal/avisos?busca=FULANO",tok=TP[3]); ok("policial ve o aviso", any(a["id"]==av for a in r["data"]["items"]))
s,r=call("DELETE",f"/api/avisos/{av}",tok=T); ok("exclui aviso", r["success"])
s,r=call("GET","/api/portal/avisos?busca=FULANO",tok=TP[3]); ok("aviso excluido some do portal", r["data"]["totalItems"]==0)
s,r=call("GET","/api/avisos?busca=FULANO&incluirExcluidos=true",tok=T); ok("aviso excluido fica no historico", r["data"]["items"][0]["excluidoEm"])
s,r=call("PUT","/api/sobreaviso",{"data":iso(hoje),"responsavel":"PP Antonio Sales","telefone":"81 98888-0000","ocorrencias":"22h: alta no HR, resgate pela UP."},tok=T); ok("registra sobreaviso", r["success"])
s,r=call("GET","/api/portal/sobreaviso",tok=TP[3]); ok("policial ve o plantao da Central", r["data"]["responsavel"]=="PP Antonio Sales" and r["data"]["ocorrencias"] is None)
wb=baixar(f"/api/sobreaviso/exportar?de={iso(hoje)}&ate={iso(hoje)}",T); ok("relatorio de sobreaviso", wb["Sobreaviso"].cell(4,2).value=="PP Antonio Sales")
# ======================= Fase 4: informativo dos plantonistas =======================
s,r=call("GET","/api/sobreaviso/informativo?mes=2025-03-01",tok=T); dm=r["data"]["dias"]
ok("rodizio das equipes do informativo de marco/2025", [d["equipe"] for d in dm[:5]]==["B","C","D","A","B"] and len(dm)==31 and dm[0]["fimDeSemana"] and dm[1]["fimDeSemana"] and not dm[2]["fimDeSemana"], str([d["equipe"] for d in dm[:5]]))
pm4=prox_mes; d1,d2,d3=pm4,pm4+D.timedelta(days=1),pm4+D.timedelta(days=2)
esc=[{"data":iso(d1),"responsavel":"Carlos Plantonista","telefone":"81 99999-0001"},{"data":iso(d2),"responsavel":"Silvio Plantonista","telefone":"81 99999-0002"},{"data":iso(d3),"responsavel":"carlos plantonista","telefone":None}]
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":esc},tok=TP[3]); ok("policial nao monta escala de plantonistas", s==403)
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":esc},tok=T); ok("salva escala de plantonistas do mes", r["success"] and r["data"]==3, r.get("message"))
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":esc},tok=T); ok("salvar de novo nao altera nada", r["data"]==0)
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":[{"data":iso(hoje),"responsavel":"X","telefone":None}]},tok=T); ok("dia de outro mes recusado", s==400)
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":[esc[0],esc[0]]},tok=T); ok("dia repetido recusado", s==400)
s,r=call("GET",f"/api/portal/informativo?mes={iso(pm4)}",tok=TP[3]); inf=r["data"]
ok("policial ve o informativo do mes", inf["dias"][0]["responsavel"]=="Carlos Plantonista" and inf["dias"][1]["telefone"]=="81 99999-0002" and inf["dias"][0]["equipe"] in "ABCD")
ok("plantonistas do mes na ordem, sem repetir", [(p["responsavel"],p["telefone"],p["dias"]) for p in inf["plantonistas"]]==[("Carlos Plantonista","81 99999-0001",2),("Silvio Plantonista","81 99999-0002",1)], str(inf["plantonistas"]))
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(pm4),"dias":[{"data":iso(d2),"responsavel":"","telefone":""}]},tok=T); ok("limpa plantonista de dia sem ocorrencias", r["data"]==1)
s,r=call("GET",f"/api/sobreaviso/informativo?mes={iso(pm4)}",tok=T); ok("dia limpo fica sem plantonista", r["data"]["dias"][1]["responsavel"] is None and r["data"]["dias"][0]["responsavel"]=="Carlos Plantonista")
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(hoje),"dias":[{"data":iso(hoje),"responsavel":" ","telefone":None}]},tok=T); ok("dia com ocorrencias nao fica sem plantonista", s==400 and "ocorr" in r["message"], r.get("message"))
s,r=call("PUT","/api/sobreaviso/mes",{"mes":iso(hoje),"dias":[{"data":iso(hoje),"responsavel":"PP Outro","telefone":"81 1"}]},tok=T)
s,r=call("GET",f"/api/sobreaviso?de={iso(hoje)}&ate={iso(hoje)}",tok=T); ok("troca de plantonista mantem as ocorrencias", r["data"][0]["responsavel"]=="PP Outro" and r["data"][0]["ocorrencias"].startswith("22h"))
# ======================= Fase 5: cache da escala publicada e compressão =======================
def cabecalhos(m, p, body=None, tok=None):
    rq = urllib.request.Request(B + p, method=m, data=json.dumps(body).encode() if body is not None else None,
        headers={"Content-Type": "application/json", "Accept-Encoding": "gzip", **({"Authorization": "Bearer " + tok} if tok else {})})
    try:
        with urllib.request.urlopen(rq, timeout=60) as x: return x.headers
    except urllib.error.HTTPError as e: return e.headers
ok("GET comprimido", cabecalhos("GET",f"/api/portal/escala-publicada?data={iso(amanha)}",tok=TP[3]).get("Content-Encoding")=="gzip")
ok("login nao e comprimido", cabecalhos("POST","/api/portal/login",{"cpf":"00000000000","senha":"x"}).get("Content-Encoding") is None)
s,r=call("DELETE",f"/api/usuarios/{oid}",tok=T); ok("exclui operador", r["success"])
s,r=call("DELETE",f"/api/cadastros/locais/{hid}",tok=T); ok("exclui hospital", r["success"])
print("FALHAS:", falhas); sys.exit(1 if falhas else 0)
