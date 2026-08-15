# Claude Code Prompt: One Back Task Game (Unity)

You are building a **One Back Task game in Unity (C#)** as part of the MCI Cognitive Therapy Platform. This is a working memory test where players judge if the current card matches the previous one.

---

## 1. Game Mechanics Overview

### What happens
1. **Display Card 1** — show for 3 seconds (player just observes)
2. **Display Card 2** — show for 3 seconds
3. **Player taps YES or NO** — "Does Card 2 match Card 1?"
4. **Feedback** — "Correct!" or "Wrong!" + RT + points
5. **Loop** — repeat until 10 comparisons complete
6. **Show summary** — accuracy, combo streak, score out of 100

### Scoring (from brief)
- **Base:** +50 pts per correct answer (500 pts for 10 rounds)
- **Fast-answer bonus:** Correct within 1 sec → +20 pts (max +200 pts)
- **Combo bonus:** 5 correct in a row → ×1.5 multiplier on that round (max +200 pts)
- **Anticipation penalty:** Answer < 150ms → -15 pts (random guess)
- **Accuracy:** d-prime score (signal detection theory) in telemetry

### Key constraint
**This is a working memory test.** Cards are shown sequentially with a short display time. Player must *remember* the previous card while viewing the current one.

---

## 2. Project Structure

```
OneBackTask-Game/
├── Assets/
│   ├── Scripts/
│   │   ├── Managers/
│   │   │   ├── GameManager.cs           (main controller)
│   │   │   ├── CardDisplayManager.cs    (card sequencing, timing)
│   │   │   ├── TelemetryManager.cs      (collect + batch events)
│   │   │   └── UIManager.cs             (display yes/no prompt, feedback)
│   │   ├── Models/
│   │   │   ├── OneBackEvent.cs          (single comparison event)
│   │   │   ├── ComboTracker.cs          (track streak)
│   │   │   └── SessionSummary.cs        (aggregated results)
│   │   └── Utils/
│   │       └── HttpClient.cs            (API calls + retry logic)
│   ├── Scenes/
│   │   └── MainGame.unity
│   ├── Prefabs/
│   │   ├── Card.prefab
│   │   ├── YesButton.prefab
│   │   └── NoButton.prefab
│   └── Resources/
│       └── config.json
└── ProjectSettings/
```

---

## 3. Core Scripts to Build

### A. Models/OneBackEvent.cs
```csharp
[System.Serializable]
public class OneBackEvent
{
    public int comparison_no;              // 1-10 (which pairing)
    public string card1_name;              // Previous card
    public string card2_name;              // Current card
    public bool cards_match;               // Actual: do they match?
    public string player_answer;           // "yes" or "no"
    public bool answer_correct;            // Did player guess right?
    public long display_time_ms;           // How long cards shown
    public long response_time_ms;          // Time from prompt to answer
    public int points_awarded;             // 50, 20, -15, etc.
    public int combo_streak;               // Streak at time of answer
    public DateTime occurred_at;
}
```

### B. Models/ComboTracker.cs
```csharp
public class ComboTracker
{
    private int currentStreak = 0;
    
    public void AddCorrect()
    {
        currentStreak++;
    }
    
    public void AddIncorrect()
    {
        currentStreak = 0;
    }
    
    public int GetStreak()
    {
        return currentStreak;
    }
    
    public bool IsComboActive()
    {
        return currentStreak >= 5;  // Combo at 5+ correct
    }
    
    public float GetComboMultiplier()
    {
        if (currentStreak >= 5) return 1.5f;
        return 1.0f;
    }
}
```

### C. Managers/CardDisplayManager.cs
```csharp
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public class CardDisplayManager : MonoBehaviour
{
    [SerializeField] private Image cardImage;
    [SerializeField] private float cardDisplayTime = 2.0f;  // 2 sec per card
    
    [SerializeField] private Sprite[] cardSprites;  // 21 tarot cards
    
    private Sprite previousCard;
    private Sprite currentCard;
    private bool isCardDisplaying = false;
    
    private void Start()
    {
        LoadCardSprites();
    }
    
    private void LoadCardSprites()
    {
        if (cardSprites == null || cardSprites.Length == 0)
        {
            // Load from Resources if not assigned
            string[] cardNames = GetCardNames();
            List<Sprite> sprites = new List<Sprite>();
            foreach (string name in cardNames)
            {
                Sprite sprite = Resources.Load<Sprite>($"Sprites/{name}");
                if (sprite != null) sprites.Add(sprite);
            }
            cardSprites = sprites.ToArray();
        }
    }
    
    public IEnumerator DisplayCardSequence()
    {
        // Pick 2 random cards for this comparison
        Sprite nextCard = cardSprites[Random.Range(0, cardSprites.Length)];
        
        // Show first card
        cardImage.sprite = previousCard;
        isCardDisplaying = true;
        yield return new WaitForSeconds(cardDisplayTime);
        
        // Show second card (current)
        currentCard = nextCard;
        cardImage.sprite = currentCard;
        yield return new WaitForSeconds(cardDisplayTime);
        
        // Hide card, show YES/NO prompt
        cardImage.sprite = null;
        isCardDisplaying = false;
    }
    
    public bool DoCardsMatch()
    {
        if (previousCard == null || currentCard == null) return false;
        return previousCard.name == currentCard.name;
    }
    
    public void UpdatePreviousCard()
    {
        previousCard = currentCard;
        currentCard = null;
    }
    
    public string GetCurrentCardName()
    {
        return currentCard ? currentCard.name : "None";
    }
    
    public string GetPreviousCardName()
    {
        return previousCard ? previousCard.name : "None";
    }
    
    private string[] GetCardNames()
    {
        return new string[]
        {
            "1. The Fool",
            "2. The Magician",
            "3. The Priestess",
            "4. The Empress",
            "5. The Emperor",
            "6. The Hierophant",
            "7. The Lovers",
            "8. The Chariot",
            "9. Justice",
            "10. The Wheel of Fortune",
            "11. Strength",
            "12. The Hanged Man",
            "13. Death",
            "14. Temperance",
            "15. The Devil",
            "16. The Tower",
            "17. The Star",
            "18. The Moon",
            "19. The Sun",
            "20. Judgement",
            "21. The World"
        };
    }
}
```

### D. Managers/GameManager.cs
```csharp
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class GameManager : MonoBehaviour
{
    [SerializeField] private CardDisplayManager cardDisplayManager;
    [SerializeField] private UIManager uiManager;
    
    private int comparisonCount = 0;  // 1-10
    private List<OneBackEvent> events = new List<OneBackEvent>();
    private ComboTracker comboTracker = new ComboTracker();
    
    private float responseStartTime;
    private bool waitingForResponse = false;
    
    public void StartGame()
    {
        StartCoroutine(GameLoop());
    }
    
    private IEnumerator GameLoop()
    {
        for (int i = 1; i <= 10; i++)
        {
            comparisonCount = i;
            uiManager.UpdateComparisonCounter(i, 10);
            
            // Display card sequence
            yield return StartCoroutine(cardDisplayManager.DisplayCardSequence());
            
            // Wait for player response
            responseStartTime = Time.time;
            waitingForResponse = true;
            
            // Show YES/NO buttons
            uiManager.ShowResponsePrompt();
            
            // Wait for player to answer (max 5 seconds)
            float timeout = 5f;
            while (waitingForResponse && timeout > 0)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
            
            if (waitingForResponse)
            {
                // Timeout: no response
                LogEvent("timeout", null, false);
                uiManager.ShowFeedback("No response!", Color.yellow);
                waitingForResponse = false;
            }
            
            // Update previous card for next loop
            cardDisplayManager.UpdatePreviousCard();
            
            yield return new WaitForSeconds(1f);  // Pause before next comparison
        }
        
        // Game over
        EndGame();
    }
    
    public void OnYesButtonPressed()
    {
        if (!waitingForResponse) return;
        
        waitingForResponse = false;
        float rtMs = (Time.time - responseStartTime) * 1000;
        bool actualMatch = cardDisplayManager.DoCardsMatch();
        bool isCorrect = actualMatch;  // Player said YES, did cards match?
        
        ProcessAnswer("yes", isCorrect, rtMs);
    }
    
    public void OnNoButtonPressed()
    {
        if (!waitingForResponse) return;
        
        waitingForResponse = false;
        float rtMs = (Time.time - responseStartTime) * 1000;
        bool actualMatch = cardDisplayManager.DoCardsMatch();
        bool isCorrect = !actualMatch;  // Player said NO, did cards NOT match?
        
        ProcessAnswer("no", isCorrect, rtMs);
    }
    
    private void ProcessAnswer(string answer, bool isCorrect, float rtMs)
    {
        int points = CalculatePoints((int)rtMs, isCorrect);
        
        if (isCorrect)
            comboTracker.AddCorrect();
        else
            comboTracker.AddIncorrect();
        
        // Apply combo multiplier
        if (comboTracker.IsComboActive())
            points = (int)(points * comboTracker.GetComboMultiplier());
        
        LogEvent(answer, isCorrect, points, (int)rtMs);
        
        // Feedback
        string feedbackText = isCorrect ? "✓ Correct!" : "✗ Wrong!";
        feedbackText += $" | RT: {(int)rtMs}ms | Points: {points} | Streak: {comboTracker.GetStreak()}";
        uiManager.ShowFeedback(feedbackText, isCorrect ? Color.green : Color.red);
    }
    
    private int CalculatePoints(int rtMs, bool isCorrect)
    {
        if (!isCorrect) return 0;  // Wrong answer = 0 points
        
        if (rtMs < 150)
            return -15;  // Anticipation penalty
        
        if (rtMs <= 1000)
            return 50 + 20;  // Base + fast-answer bonus
        
        return 50;  // Base only
    }
    
    private void LogEvent(string answer, bool? isCorrect, int points = 0, int rtMs = 0)
    {
        events.Add(new OneBackEvent
        {
            comparison_no = comparisonCount,
            card1_name = cardDisplayManager.GetPreviousCardName(),
            card2_name = cardDisplayManager.GetCurrentCardName(),
            cards_match = cardDisplayManager.DoCardsMatch(),
            player_answer = answer,
            answer_correct = isCorrect ?? false,
            display_time_ms = 2000,
            response_time_ms = rtMs,
            points_awarded = points,
            combo_streak = comboTracker.GetStreak(),
            occurred_at = System.DateTime.Now
        });
    }
    
    private void EndGame()
    {
        int correctCount = events.Count(e => e.answer_correct);
        int totalPoints = events.Sum(e => e.points_awarded);
        float accuracy = correctCount / (float)events.Count * 100;
        
        Debug.Log($"✓ Game End: {correctCount}/10 correct, {totalPoints} pts, {accuracy:F1}% accuracy");
        
        // Send batch
        TelemetryManager.Instance.SendSessionBatch(events, correctCount, totalPoints, accuracy);
    }
}
```

### E. Managers/TelemetryManager.cs
```csharp
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using System.Net.Http;
using System.Text;

public class TelemetryManager : MonoBehaviour
{
    public static TelemetryManager Instance { get; private set; }
    
    private string sessionId;
    private string patientId;
    private string apiUrl;
    
    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
        
        LoadConfig();
    }
    
    private void LoadConfig()
    {
        TextAsset config = Resources.Load<TextAsset>("config");
        var json = JsonConvert.DeserializeObject<ConfigData>(config.text);
        apiUrl = json.api_url;
        patientId = json.patient_id;
    }
    
    public async void SendSessionBatch(List<OneBackEvent> events, int correctCount, int totalPoints, float accuracy)
    {
        var payload = new
        {
            session_id = System.Guid.NewGuid().ToString(),
            patient_id = patientId,
            game_code = "ONE_BACK_TASK",
            difficulty_tier = 1,
            started_at = System.DateTime.Now.AddMinutes(-5),
            ended_at = System.DateTime.Now,
            session_status = "completed",
            
            events = events.Select(e => new
            {
                sequence_no = e.comparison_no,
                phase_code = "MEMORY_TEST",
                metric_code = "WORKING_MEMORY_ACCURACY",
                event_value = new
                {
                    card1 = e.card1_name,
                    card2 = e.card2_name,
                    match = e.cards_match,
                    answer = e.player_answer,
                    correct = e.answer_correct,
                    rt_ms = e.response_time_ms,
                    points = e.points_awarded,
                    combo = e.combo_streak
                },
                occurred_at = e.occurred_at
            }).ToArray(),
            
            // Summary
            correct_count = correctCount,
            total_points = totalPoints,
            accuracy_percent = accuracy,
            normalized_score = (totalPoints / 1000f) * 100  // out of 100
        };
        
        string json = JsonConvert.SerializeObject(payload);
        
        try
        {
            using (var client = new HttpClient())
            {
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                var response = await client.PostAsync($"{apiUrl}/api/sessions/log", content);
                
                if (response.IsSuccessStatusCode)
                {
                    Debug.Log("✓ Session batch sent successfully");
                }
                else
                {
                    Debug.LogError($"✗ Failed: {response.StatusCode}");
                    SaveToLocalStorage(json);
                }
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"Exception: {ex.Message}");
            SaveToLocalStorage(json);
        }
    }
    
    private void SaveToLocalStorage(string json)
    {
        string key = $"pending_batch_{System.Guid.NewGuid()}";
        PlayerPrefs.SetString(key, json);
        Debug.Log($"Saved to local storage: {key}");
    }
}
```

### F. Managers/UIManager.cs
```csharp
using UnityEngine;
using UnityEngine.UI;
using System.Collections;

public class UIManager : MonoBehaviour
{
    [SerializeField] private Text cardDisplayText;
    [SerializeField] private Text comparisonCounterText;
    [SerializeField] private Text feedbackText;
    [SerializeField] private Button yesButton;
    [SerializeField] private Button noButton;
    [SerializeField] private CanvasGroup responsePromptPanel;
    
    public void ShowResponsePrompt()
    {
        responsePromptPanel.alpha = 1f;
        responsePromptPanel.interactable = true;
        cardDisplayText.text = "Do the cards match?";
    }
    
    public void HideResponsePrompt()
    {
        responsePromptPanel.alpha = 0f;
        responsePromptPanel.interactable = false;
    }
    
    public void UpdateComparisonCounter(int current, int total = 10)
    {
        comparisonCounterText.text = $"{current}/{total}";
    }
    
    public void ShowFeedback(string message, Color color)
    {
        feedbackText.text = message;
        feedbackText.color = color;
        
        StartCoroutine(FadeFeedback());
    }
    
    private IEnumerator FadeFeedback()
    {
        yield return new WaitForSeconds(2f);
        feedbackText.text = "";
        HideResponsePrompt();
    }
}
```

---

## 4. Scene Setup (Unity Editor)

1. **Canvas** with:
   - Image for card display (center, 200x300)
   - Text for comparison counter (e.g., "1/10")
   - Text for feedback (e.g., "✓ Correct! RT: 342ms | Points: 70")
   - Panel with YES/NO buttons (hidden by default)

2. **Attach Scripts:**
   - GameManager → main GameObject
   - CardDisplayManager → main GameObject
   - TelemetryManager → main GameObject
   - UIManager → Canvas

3. **Wire up references:**
   - YES button onClick → GameManager.OnYesButtonPressed()
   - NO button onClick → GameManager.OnNoButtonPressed()

---

## 5. Config File (Resources/config.json)

```json
{
  "api_url": "https://api.example.com",
  "patient_id": "b2d4f6a8-xxxx",
  "card_display_time_sec": 2.0,
  "max_comparisons": 10,
  "response_timeout_sec": 5.0
}
```

---

## 6. Build Steps (for Claude Code)

1. Create new Unity project (2023.2+, 2D template)
2. Copy 21 PNG tarot cards + card_back.png to Assets/Sprites/
3. Create Models: OneBackEvent.cs, ComboTracker.cs
4. Create Managers: CardDisplayManager.cs, GameManager.cs, TelemetryManager.cs, UIManager.cs
5. Set up scene in Unity Editor (Canvas, buttons, images)
6. Wire up button callbacks
7. Test: Play game, 10 comparisons, score calculated
8. Integrate real API when backend ready

---

## 7. Key Features

✅ **Working Memory Test:** 10 comparisons of sequential cards  
✅ **Scoring:** 50 pts base + 20 pts fast bonus + combo multiplier  
✅ **Combo Tracker:** 5+ correct in a row = ×1.5 multiplier  
✅ **Anticipation Penalty:** <150ms = -15 pts  
✅ **Random Card Selection:** Each comparison uses 2 random tarot cards  
✅ **UI Feedback:** "✓ Correct! RT: XXXms | Points: YY | Streak: Z"  
✅ **Telemetry:** Batch all 10 events + summary (accuracy, total points)  
✅ **Retry Logic:** If send fails, save to LocalStorage  

---

## 8. Testing Checklist

- [ ] Copy 21 PNG cards + card_back.png to Assets/Sprites/
- [ ] Set PNG import to "Sprite (2D and UI)"
- [ ] Cards display for 2 sec each
- [ ] YES/NO buttons appear after cards disappear
- [ ] Scoring calculates correctly
- [ ] Combo tracker works (5+ correct = ×1.5)
- [ ] Feedback shows RT + points + streak
- [ ] 10 comparisons complete, session ends
- [ ] Batch sends to API with all events
- [ ] LocalStorage saves if network fails

---

## 9. Claude Code Handoff

```
/mcp-setup

Build One Back Task game in Unity using 21 Tarot cards.

ASSETS:
- 21 tarot cards from D:\Claude\Card game\Tarot Cats\ (copy to Assets/Sprites/)
- card_back.png (optional: for visual feedback)

GAME MECHANICS:
- 10 comparisons total
- Each: show card1 (3sec) → show card2 (3sec) → player answers YES/NO
- Player judges: "Do they match?"
- Scoring: 50 pts base + 20 pts if <1 sec + combo multiplier (5+ correct = ×1.5)

SCRIPTS TO BUILD:
1. OneBackEvent.cs (event model with match/answer/RT data)
2. ComboTracker.cs (track streak, apply multiplier)
3. CardDisplayManager.cs (show cards, track current/previous)
4. GameManager.cs (main loop, scoring logic, telemetry)
5. TelemetryManager.cs (batch sending)
6. UIManager.cs (feedback, buttons, counter)

SCENE:
- Canvas with card image, YES/NO buttons, feedback text
- Attach GameManager, CardDisplayManager, TelemetryManager

After building, test: play 10 comparisons, check scoring, verify telemetry batch.
```

---

## 10. Expected Telemetry Payload

```json
{
  "session_id": "...",
  "game_code": "ONE_BACK_TASK",
  "events": [
    {
      "comparison_no": 1,
      "card1_name": "The Fool",
      "card2_name": "Justice",
      "cards_match": false,
      "player_answer": "no",
      "answer_correct": true,
      "response_time_ms": 487,
      "points_awarded": 50,
      "combo_streak": 1
    },
    {
      "comparison_no": 2,
      "card1_name": "Justice",
      "card2_name": "Justice",
      "cards_match": true,
      "player_answer": "yes",
      "answer_correct": true,
      "response_time_ms": 642,
      "points_awarded": 85,
      "combo_streak": 2
    }
  ],
  "correct_count": 7,
  "total_points": 520,
  "accuracy_percent": 70.0,
  "normalized_score": 52.0
}
```

---


