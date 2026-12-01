using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UIManager : MonoBehaviour
{
    [Header("Информационные панели")]
    public TextMeshProUGUI remainingTimeText;
    public TextMeshProUGUI currentTimeText;
    public TextMeshProUGUI weatherText;
    public TextMeshProUGUI alphaText;
    public TextMeshProUGUI statusText;
    
    [Header("Предупреждения")]
    public GameObject warningPanel;
    public TextMeshProUGUI warningText;
    
    [Header("Кнопки")]
    public Button validateButton;
    public Button resetButton;
    
    public void UpdateTimeDisplay(float remaining, float current)
    {
        if (remainingTimeText != null)
            remainingTimeText.text = $"Осталось: {remaining:F1} мин";
        
        if (currentTimeText != null)
            currentTimeText.text = $"Прошло: {current:F1} мин";
    }
    
    public void UpdateWeatherDisplay(float coeff)
    {
        if (weatherText != null)
        {
            string weather = "Ясно";
            if (coeff < 0.7f) weather = "Гроза";
            else if (coeff < 0.85f) weather = "Дождь";
            else if (coeff < 0.95f) weather = "Облачно";
            
            weatherText.text = $"Погода: {weather} (×{coeff:F2})";
        }
    }
    
    public void UpdateAlphaDisplay(float alpha)
    {
        if (alphaText != null)
            alphaText.text = $"Коэф. достижимости: α = {alpha:F2}";
    }
    
    public void UpdateStatus(string status)
    {
        if (statusText != null)
            statusText.text = status;
    }

    public void ClearAlphaDisplay()
    {
        if (alphaText != null)
            alphaText.text = "";
    }
    
    public void ShowWarning(string message)
    {
        if (warningPanel != null)
        {
            warningPanel.SetActive(true);
            if (warningText != null)
                warningText.text = message;
            
            Invoke(nameof(HideWarning), 3f);
        }
    }
    
    void HideWarning()
    {
        if (warningPanel != null)
            warningPanel.SetActive(false);
    }
}