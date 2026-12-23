namespace ERRFO;

internal static class OverhaulSettingsText
{
    internal const string PageKey="errfo_settings_page";
    internal const string Title="Realism Overhaul";
    private static readonly Dictionary<Languages,string[]> translations=new()
    {
        [Languages.English]=new[]{"Enable casing physics","Enable collisions between casings","Casing limit","Casing lifetime","Unlimited"},
        [Languages.ChineseSimplified]=new[]{"启用空弹壳物理","启用空弹壳间碰撞","空弹壳数量限制","空弹壳存在时长限制","不限制"},
        [Languages.ChineseTraditional]=new[]{"啟用空彈殼物理","啟用空彈殼間碰撞","空彈殼數量限制","空彈殼存在時間限制","不限制"},
        [Languages.Italian]=new[]{"Abilita fisica dei bossoli","Abilita collisioni tra bossoli","Limite dei bossoli","Durata dei bossoli","Illimitato"},
        [Languages.Spanish]=new[]{"Activar física de los casquillos","Activar colisiones entre casquillos","Límite de casquillos","Duración de los casquillos","Sin límite"},
        [Languages.German]=new[]{"Hülsenphysik aktivieren","Kollisionen zwischen Hülsen aktivieren","Maximale Hülsenanzahl","Lebensdauer der Hülsen","Unbegrenzt"},
        [Languages.French]=new[]{"Activer la physique des douilles","Activer les collisions entre douilles","Limite de douilles","Durée de vie des douilles","Illimité"},
        [Languages.Ukrainian]=new[]{"Увімкнути фізику гільз","Увімкнути зіткнення між гільзами","Максимальна кількість гільз","Час існування гільз","Без обмежень"},
        [Languages.Russian]=new[]{"Включить физику гильз","Включить столкновения между гильзами","Максимальное количество гильз","Время существования гильз","Без ограничений"},
        [Languages.Hungarian]=new[]{"Hüvelyfizika engedélyezése","Hüvelyek közötti ütközések engedélyezése","Hüvelyek maximális száma","Hüvelyek élettartama","Korlátlan"},
        [Languages.Arabic]=new[]{"تفعيل فيزياء فوارغ الطلقات","تفعيل التصادم بين فوارغ الطلقات","الحد الأقصى لفوارغ الطلقات","مدة بقاء فوارغ الطلقات","بلا حدود"},
        [Languages.Portuguese]=new[]{"Ativar física dos estojos","Ativar colisões entre estojos","Limite de estojos","Tempo de permanência dos estojos","Sem limite"},
        [Languages.Polish]=new[]{"Włącz fizykę łusek","Włącz kolizje między łuskami","Limit łusek","Czas pozostawania łusek","Bez limitu"},
        [Languages.Turkish]=new[]{"Kovan fiziğini etkinleştir","Kovanlar arası çarpışmaları etkinleştir","Kovan sayısı sınırı","Kovanların kalma süresi","Sınırsız"},
        [Languages.Japanese]=new[]{"薬莢の物理演算を有効化","薬莢同士の衝突を有効化","薬莢の最大数","薬莢の表示時間","無制限"},
        [Languages.Korean]=new[]{"탄피 물리 효과 활성화","탄피 간 충돌 활성화","탄피 수 제한","탄피 유지 시간","무제한"}
    };
    internal static string HullRangeLabel(Languages language)=>language switch
    {
        Languages.ChineseSimplified=>"航向机枪手开火距离",
        Languages.ChineseTraditional=>"航向機槍手開火距離",
        Languages.Italian=>"Distanza di fuoco del mitragliere di scafo",
        Languages.Spanish=>"Distancia de disparo del ametrallador del casco",
        Languages.German=>"Feuerreichweite des Bugschützen",
        Languages.French=>"Distance de tir du mitrailleur de caisse",
        Languages.Ukrainian=>"Дальність вогню курсового кулемета",
        Languages.Russian=>"Дальность огня курсового пулемёта",
        Languages.Hungarian=>"A homlokgéppuska tűztávolsága",
        Languages.Arabic=>"مدى إطلاق نار رشاش مقدمة الهيكل",
        Languages.Portuguese=>"Alcance de tiro do metralhador do casco",
        Languages.Polish=>"Zasięg ognia kadłubowego karabinu maszynowego",
        Languages.Turkish=>"Gövde makineli tüfeği atış menzili",
        Languages.Japanese=>"車体機銃手の射撃距離",
        Languages.Korean=>"차체 기관총 사수의 사격 거리",
        _=>"Hull machine gunner firing range"
    };
    internal static string CoverLabel(Languages language)=>language switch
    {
        Languages.ChineseSimplified=>"隐蔽指令生效时长（秒）",
        Languages.ChineseTraditional=>"隱蔽指令生效時間（秒）",
        Languages.Italian=>"Durata dell’ordine «Al riparo» (s)",
        Languages.Spanish=>"Duración de la orden «A cubierto» (s)",
        Languages.German=>"Dauer des Befehls „Deckung“ (Sek.)",
        Languages.French=>"Durée de l’ordre « À couvert » (s)",
        Languages.Ukrainian=>"Тривалість наказу «В укриття» (с)",
        Languages.Russian=>"Длительность приказа «В укрытие» (с)",
        Languages.Hungarian=>"A „Fedezékbe” parancs időtartama (mp)",
        Languages.Arabic=>"مدة أمر الاحتماء (ثانية)",
        Languages.Portuguese=>"Duração da ordem «Abrigar-se» (s)",
        Languages.Polish=>"Czas trwania rozkazu „Kryć się” (s)",
        Languages.Turkish=>"“Siper alın” emrinin süresi (sn.)",
        Languages.Japanese=>"「身を隠せ」命令の有効時間（秒）",
        Languages.Korean=>"엄폐 명령 지속 시간(초)",
        _=>"Take cover order duration (seconds)"
    };
    private static readonly Dictionary<Languages,string[]> gridTranslations=new()
    {
        [Languages.English]=new[]{"Map grid type","Mod","Vanilla","Off"},
        [Languages.ChineseSimplified]=new[]{"地图网格类型","模组","原版","关闭"},
        [Languages.ChineseTraditional]=new[]{"地圖網格類型","模組","原版","關閉"},
        [Languages.Italian]=new[]{"Tipo di griglia della mappa","Mod","Gioco base","Disattivata"},
        [Languages.Spanish]=new[]{"Tipo de cuadrícula del mapa","Mod","Juego base","Desactivada"},
        [Languages.German]=new[]{"Kartenrastertyp","Mod","Basisspiel","Aus"},
        [Languages.French]=new[]{"Type de quadrillage de la carte","Mod","Jeu de base","Désactivé"},
        [Languages.Ukrainian]=new[]{"Тип сітки мапи","Мод","Базова гра","Вимкнено"},
        [Languages.Russian]=new[]{"Тип сетки карты","Мод","Базовая игра","Выкл."},
        [Languages.Hungarian]=new[]{"Térképrács típusa","Mod","Alapjáték","Kikapcsolva"},
        [Languages.Arabic]=new[]{"نوع شبكة الخريطة","التعديل","اللعبة الأساسية","إيقاف"},
        [Languages.Portuguese]=new[]{"Tipo de grade do mapa","Mod","Jogo base","Desativada"},
        [Languages.Polish]=new[]{"Typ siatki mapy","Mod","Gra podstawowa","Wyłączona"},
        [Languages.Turkish]=new[]{"Harita ızgarası türü","Mod","Temel oyun","Kapalı"},
        [Languages.Japanese]=new[]{"マップグリッドの種類","Mod","バニラ","オフ"},
        [Languages.Korean]=new[]{"지도 격자 유형","모드","바닐라","끄기"}
    };
    private static readonly Dictionary<Languages,string> enabledTranslations=new()
    {
        [Languages.English]="Enable empty casings",
        [Languages.ChineseSimplified]="启用空弹壳",
        [Languages.ChineseTraditional]="啟用空彈殼",
        [Languages.Italian]="Abilita bossoli vuoti",
        [Languages.Spanish]="Activar casquillos vacíos",
        [Languages.German]="Leere Hülsen aktivieren",
        [Languages.French]="Activer les douilles vides",
        [Languages.Ukrainian]="Увімкнути порожні гільзи",
        [Languages.Russian]="Включить пустые гильзы",
        [Languages.Hungarian]="Üres hüvelyek engedélyezése",
        [Languages.Arabic]="تفعيل فوارغ الطلقات",
        [Languages.Portuguese]="Ativar estojos vazios",
        [Languages.Polish]="Włącz puste łuski",
        [Languages.Turkish]="Boş kovanları etkinleştir",
        [Languages.Japanese]="空薬莢を有効化",
        [Languages.Korean]="빈 탄피 활성화",
    };
    internal static string EnabledLabel=>enabledTranslations.GetValueOrDefault(Language.currentlanguage)??enabledTranslations[Languages.English];
    private static readonly Dictionary<Languages,string> radiusTranslations=new()
    {
        [Languages.English]="Debris activity radius",
        [Languages.ChineseSimplified]="散落物活动半径",
        [Languages.ChineseTraditional]="散落物活動半徑",
        [Languages.Italian]="Raggio di attività dei residui",
        [Languages.Spanish]="Radio de actividad de los restos",
        [Languages.German]="Aktivitätsradius ausgeworfener Teile",
        [Languages.French]="Rayon d’activité des débris",
        [Languages.Ukrainian]="Радіус активності уламків",
        [Languages.Russian]="Радиус активности выброшенных деталей",
        [Languages.Hungarian]="Hüvelyek és lánctagok aktivitási sugara",
        [Languages.Arabic]="نطاق نشاط المخلفات",
        [Languages.Portuguese]="Raio de atividade dos detritos",
        [Languages.Polish]="Promień aktywności wyrzucanych elementów",
        [Languages.Turkish]="Döküntü etkinlik yarıçapı",
        [Languages.Japanese]="排出物の有効半径",
        [Languages.Korean]="배출물 활성 반경",
    };
    internal static string RadiusFor(Languages language)=>radiusTranslations.GetValueOrDefault(language)??radiusTranslations[Languages.English];
    internal static string RadiusLabel(bool warning)=>Warning(RadiusFor(Language.currentlanguage),warning);
    private static string Warning(string label,bool warning)=>warning?label+"\n<size=15><color=#ff9b30>"+Language.GetText("impacts_performance")+"</color></size>":label;
    private static string[] GridRows=>gridTranslations.GetValueOrDefault(Language.currentlanguage)??gridTranslations[Languages.English];
    internal static string GridLabel=>GridRows[0];
    internal static string GridOption(int index)=>GridRows[index+1];
    internal static string Text(int index)=>For(Language.currentlanguage,index);
    internal static string For(Languages language,int index)=>translations.TryGetValue(language,out var rows)?rows[index]:translations[Languages.English][index];
    internal static string Unlimited(bool lifetime=false)=>lifetime&&Language.currentlanguage==Languages.ChineseSimplified?"无限制":lifetime&&Language.currentlanguage==Languages.ChineseTraditional?"無限制":Text(4);
    internal static string Label(int index,bool warning)
    {
        string label=Text(index);
        if(warning)label+="\n<size=15><color=#ff9b30>"+Language.GetText("impacts_performance")+"</color></size>";
        return label;
    }
}
