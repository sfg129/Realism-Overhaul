namespace ERRFOArmorViewer;

internal sealed record ViewerText(string Main,string Outside,string Normal,string Geometric,string Required,string Simulated,string Error)
{
    private static readonly Dictionary<Languages,ViewerText> rows=new()
    {
        [Languages.English]=new("Main armor","External armor","Normal thickness","Geometric equivalent","Penetration required (geometry)","Penetration required (simulation)","Armor viewer unavailable"),
        [Languages.ChineseSimplified]=new("主装甲","外部装甲","法线厚度：","几何等效：","击穿等效（几何）：","击穿等效（模拟）：","装甲检查器暂不可用"),
        [Languages.ChineseTraditional]=new("主裝甲","外部裝甲","法線厚度：","幾何等效：","擊穿等效（幾何）：","擊穿等效（模擬）：","裝甲檢查器暫不可用"),
        [Languages.Italian]=new("Corazza principale","Corazza esterna","Spessore normale","Equivalente geometrico","Penetrazione richiesta (geometria)","Penetrazione richiesta (simulazione)","Vista corazza non disponibile"),
        [Languages.Spanish]=new("Blindaje principal","Blindaje externo","Grosor normal","Equivalente geométrico","Penetración necesaria (geometría)","Penetración necesaria (simulación)","Visor de blindaje no disponible"),
        [Languages.German]=new("Hauptpanzerung","Außenpanzerung","Senkrechte Stärke","Geometrisches Äquivalent","Nötiger Durchschlag (Geometrie)","Nötiger Durchschlag (Simulation)","Panzerungsansicht nicht verfügbar"),
        [Languages.French]=new("Blindage principal","Blindage externe","Épaisseur normale","Équivalent géométrique","Pénétration requise (géométrie)","Pénétration requise (simulation)","Vue du blindage indisponible"),
        [Languages.Ukrainian]=new("Основна броня","Зовнішня броня","Товщина по нормалі","Геометричний еквівалент","Потрібне пробиття (геометрія)","Потрібне пробиття (симуляція)","Перегляд броні недоступний"),
        [Languages.Russian]=new("Основная броня","Внешняя броня","Толщина по нормали","Геометрический эквивалент","Требуемое пробитие (геометрия)","Требуемое пробитие (симуляция)","Просмотр брони недоступен"),
        [Languages.Hungarian]=new("Főpáncélzat","Külső páncélzat","Merőleges vastagság","Geometriai egyenérték","Szükséges átütés (geometria)","Szükséges átütés (szimuláció)","A páncélnézet nem érhető el"),
        [Languages.Arabic]=new("الدرع الرئيسي","الدرع الخارجي","السماكة العمودية","المكافئ الهندسي","الاختراق المطلوب (هندسي)","الاختراق المطلوب (محاكاة)","عرض الدروع غير متاح"),
        [Languages.Portuguese]=new("Blindagem principal","Blindagem externa","Espessura normal","Equivalente geométrico","Penetração necessária (geometria)","Penetração necessária (simulação)","Visor de blindagem indisponível"),
        [Languages.Polish]=new("Pancerz główny","Pancerz zewnętrzny","Grubość prostopadła","Odpowiednik geometryczny","Wymagane przebicie (geometria)","Wymagane przebicie (symulacja)","Widok pancerza niedostępny"),
        [Languages.Turkish]=new("Ana zırh","Dış zırh","Dik kalınlık","Geometrik eşdeğer","Gerekli deliş (geometri)","Gerekli deliş (simülasyon)","Zırh görünümü kullanılamıyor"),
        [Languages.Japanese]=new("主装甲","外部装甲","法線方向の厚さ","幾何学的な実効厚","必要貫通力（幾何）","必要貫通力（シミュレーション）","装甲ビューアを利用できません"),
        [Languages.Korean]=new("주 장갑","외부 장갑","법선 두께","기하학적 등가 두께","필요 관통력 (기하)","필요 관통력 (시뮬레이션)","장갑 보기를 사용할 수 없습니다")
    };
    internal static ViewerText Current=>rows.GetValueOrDefault(Language.currentlanguage)??rows[Languages.English];
}
